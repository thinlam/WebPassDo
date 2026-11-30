using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using PassDo.Application.Common.Exceptions;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Common.Options;
using PassDo.Application.Orders.Commands.CreateOrder;
using PassDo.Application.Orders.Commands.OrderActions;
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
        await As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, "/uploads/p.png"), default);
        await As(_seller).Actions.Handle(new ConfirmPaymentCommand(created.Id, null), default);
        return created.Id;
    }

    [Fact]
    public async Task BuyerCannotCancel_AfterSendingProof()
    {
        await Seed();
        var created = await As(_buyer).Create.Handle(Order(PaymentMethod.BankTransfer), default);
        await As(_buyer).Actions.Handle(new UploadPaymentProofCommand(created.Id, "/uploads/p.png"), default);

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
}
