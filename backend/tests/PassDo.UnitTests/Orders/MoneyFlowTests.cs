using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Application.Orders.Commands.CreateOrder;
using PassDo.Application.Orders.Commands.OrderActions;
using PassDo.Application.Orders.Jobs;
using PassDo.Domain.Entities;
using PassDo.Domain.Enums;
using PassDo.Infrastructure.Persistence;
using PassDo.Infrastructure.Services;

namespace PassDo.UnitTests.Orders;

public class MoneyFlowTests
{
    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _seller = Guid.NewGuid();
    private readonly Guid _buyer = Guid.NewGuid();
    private readonly Guid _product = Guid.NewGuid();
    private readonly Guid _address = Guid.NewGuid();
    private readonly ShippingCalculator _shipping = new(Options.Create(new ShippingOptions()));
    private readonly Mock<INotificationService> _notifications = new();

    // A fresh context per call mirrors one HTTP request.
    private (PassDoDbContext Db, OrderActionHandler Actions, CreateOrderCommandHandler Create) As(Guid userId)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(x => x.UserId).Returns(userId);
        user.Setup(x => x.Role).Returns("User");
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);
        var db = new PassDoDbContext(
            new DbContextOptionsBuilder<PassDoDbContext>().UseInMemoryDatabase(_db).Options, user.Object, clock.Object);
        return (db,
            new OrderActionHandler(db, user.Object, _shipping, clock.Object, _notifications.Object),
            new CreateOrderCommandHandler(db, user.Object, _shipping, clock.Object, _notifications.Object));
    }

    private async Task Seed()
    {
        var db = As(_seller).Db;
        var category = new Category { Name = "C" };
        var bank = new UserBankAccount { UserId = _seller, BankName = "VCB", AccountNumber = "0123456789", AccountHolderName = "S" };
        db.Categories.Add(category);
        db.Users.AddRange(
            new User { Id = _seller, Email = "s@test", FullName = "S" },
            new User { Id = _buyer, Email = "b@test", FullName = "B" });
        foreach (var (id, owner) in new[] { (Guid.NewGuid(), _seller), (_address, _buyer) })
        {
            db.UserAddresses.Add(new UserAddress
            {
                Id = id, UserId = owner, RecipientName = "N", PhoneNumber = "0900000000",
                Province = "TP.HCM", District = "Quận 1", Ward = "W", StreetAddress = "1", IsDefault = true
            });
        }

        db.UserBankAccounts.Add(bank);
        db.Products.Add(new Product
        {
            Id = _product, Name = "P", Description = "D", SellingPrice = 100, OriginalPrice = 200,
            Status = ProductStatus.Active, Quantity = 1, SellerId = _seller, CategoryId = category.Id,
            BankAccountId = bank.Id, Location = "HCM"
        });
        await db.SaveChangesAsync();
    }

    private CreateOrderCommand Order(PaymentMethod method, string? key = null, string? note = null)
        => new(_product, 1, _address, DeliverySpeed.Standard, method, note, key);

    private async Task<Guid> PaidBankOrder()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.BankTransfer), default);
        await As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, await TestAttachments.AddAsync(As(_buyer).Db, created.Id, _buyer)), default);
        await As(_seller).Actions.Handle(new ConfirmPaymentCommand(created.Id, null), default);
        return created.Id;
    }

    [Fact]
    public async Task BuyerCannotCancel_AfterSendingProof()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.BankTransfer), default);
        await As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, await TestAttachments.AddAsync(As(_buyer).Db, created.Id, _buyer)), default);

        await FluentActions.Awaiting(() => As(_buyer).Actions.Handle(new CancelOrderCommand(created.Id, "x"), default))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task SellerCancel_AfterConfirm_ReleasesProduct_AndTracksRefund()
    {
        var id = await PaidBankOrder();
        await As(_seller).Actions.Handle(new ConfirmOrderCommand(id, null), default);

        var cancelled = await As(_seller).Actions.Handle(
            new SellerCancelCommand(id, OrderRejectReason.OutOfStock, null), default);

        cancelled.Status.Should().Be(nameof(OrderStatus.Cancelled));
        cancelled.PaymentStatus.Should().Be(nameof(PaymentStatus.RefundPending));
        (await As(_seller).Db.Products.FirstAsync(x => x.Id == _product)).Status.Should().Be(ProductStatus.Active);

        var refunded = await As(_buyer).Actions.Handle(new ConfirmRefundCommand(id), default);
        refunded.PaymentStatus.Should().Be(nameof(PaymentStatus.Refunded));
        refunded.Status.Should().Be(nameof(OrderStatus.Cancelled));
    }

    [Fact]
    public async Task OnlyBuyerCanConfirmRefund()
    {
        var id = await PaidBankOrder();
        await As(_buyer).Actions.Handle(new CancelOrderCommand(id, "x"), default);

        await FluentActions.Awaiting(() => As(_seller).Actions.Handle(new ConfirmRefundCommand(id), default))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task SameIdempotencyKey_ReturnsSameOrder_DifferentPayloadConflicts()
    {
        await Seed();
        var first = await As(_buyer).Create.Handle(Order(PaymentMethod.CashOnDelivery, "k1"), default);
        var second = await As(_buyer).Create.Handle(Order(PaymentMethod.CashOnDelivery, "k1"), default);

        second.Id.Should().Be(first.Id);
        (await As(_buyer).Db.Orders.CountAsync()).Should().Be(1);
        await FluentActions.Awaiting(() => As(_buyer).Create.Handle(Order(PaymentMethod.CashOnDelivery, "k1", "other"), default))
            .Should().ThrowAsync<ConflictException>();
    }

    private OrderTimeoutProcessor Job(TimeSpan later)
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow.Add(later));
        return new OrderTimeoutProcessor(As(Guid.Empty).Db, clock.Object, _notifications.Object, new OrderPolicyOptions());
    }

    [Fact]
    public async Task Job_CancelsUnpaidOrder_OnlyAfterDeadline_AndOnce()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.BankTransfer), default);

        (await Job(TimeSpan.FromHours(23)).ProcessAsync(created.Id, default)).Should().BeFalse();
        (await Job(TimeSpan.FromHours(25)).ProcessAsync(created.Id, default)).Should().BeTrue();
        (await Job(TimeSpan.FromHours(26)).ProcessAsync(created.Id, default)).Should().BeFalse();

        var order = await As(_buyer).Db.Orders.FirstAsync(x => x.Id == created.Id);
        order.Status.Should().Be(OrderStatus.Cancelled);
        (await As(_seller).Db.Products.FirstAsync(x => x.Id == _product)).Status.Should().Be(ProductStatus.Active);
    }

    [Fact]
    public async Task Job_AutoCompletesDeliveredOrder_AndMarksProductSold()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.CashOnDelivery), default);
        await As(_seller).Actions.Handle(new ConfirmOrderCommand(created.Id, null), default);
        await As(_seller).Actions.Handle(new MarkPreparedCommand(created.Id), default);
        await As(_seller).Actions.Handle(
            new HandOverToCourierCommand(created.Id, "A", "0900000000", "GHN", null, null, null, null, null), default);
        await As(_buyer).Actions.Handle(new ConfirmDeliveredCommand(created.Id), default);

        var later = TimeSpan.FromDays(4);
        (await Job(later).FindDueAsync(default)).Should().Contain(created.Id);
        (await Job(later).ProcessAsync(created.Id, default)).Should().BeTrue();

        (await As(_buyer).Db.Orders.FirstAsync(x => x.Id == created.Id)).Status.Should().Be(OrderStatus.Completed);
        (await As(_seller).Db.Products.FirstAsync(x => x.Id == _product)).Status.Should().Be(ProductStatus.Sold);
    }

    [Fact]
    public async Task RejectedProof_ReturnsToUnpaid_AndForeignFileIsRefused()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.BankTransfer), default);
        var foreign = await TestAttachments.AddAsync(As(_seller).Db, created.Id, _seller);
        await FluentActions.Awaiting(() => As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, foreign), default))
            .Should().ThrowAsync<ConflictException>();

        var mine = await TestAttachments.AddAsync(As(_buyer).Db, created.Id, _buyer);
        await As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, mine), default);
        var rejected = await As(_seller).Actions.Handle(new RejectPaymentProofCommand(created.Id, "Chưa nhận được tiền"), default);

        rejected.PaymentStatus.Should().Be(nameof(PaymentStatus.Unpaid));
        rejected.Status.Should().Be(nameof(OrderStatus.AwaitingPayment));
    }

    [Fact]
    public async Task Refund_WithAccountAndProof_IsAutoConfirmedAfterDeadline()
    {
        var id = await PaidBankOrder();
        await As(_buyer).Actions.Handle(new CancelOrderCommand(id, "x"), default);
        await As(_buyer).Actions.Handle(new SetRefundAccountCommand(id, "VCB", "999", "B"), default);
        var proof = await TestAttachments.AddAsync(As(_seller).Db, id, _seller, AttachmentKinds.RefundProof);
        await As(_seller).Actions.Handle(new UploadRefundProofCommand(id, proof), default);

        (await Job(TimeSpan.FromDays(1)).ProcessAsync(id, default)).Should().BeFalse();
        (await Job(TimeSpan.FromDays(4)).ProcessAsync(id, default)).Should().BeTrue();
        (await As(_buyer).Db.Orders.FirstAsync(x => x.Id == id)).PaymentStatus.Should().Be(PaymentStatus.Refunded);
    }
}
