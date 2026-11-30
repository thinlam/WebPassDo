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

public class ReturnDisputeFlowTests
{
    private static readonly RefundAccountInput Account = new("VCB", "999", "BUYER");

    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _seller = Guid.NewGuid();
    private readonly Guid _buyer = Guid.NewGuid();
    private readonly Guid _admin = Guid.NewGuid();
    private readonly Guid _product = Guid.NewGuid();
    private readonly Guid _address = Guid.NewGuid();
    private readonly ShippingCalculator _shipping = new(Options.Create(new ShippingOptions()));
    private readonly Mock<INotificationService> _notifications = new();

    private (PassDoDbContext Db, OrderActionHandler Actions, CreateOrderCommandHandler Create) As(
        Guid userId, string role = "User", string? adminReason = null, TimeSpan later = default)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(x => x.UserId).Returns(userId);
        user.Setup(x => x.Role).Returns(role);
        user.Setup(x => x.AdminReason).Returns(adminReason);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow.Add(later));
        var db = new PassDoDbContext(
            new DbContextOptionsBuilder<PassDoDbContext>().UseInMemoryDatabase(_db).Options, user.Object, clock.Object);
        return (db,
            new OrderActionHandler(db, user.Object, _shipping, clock.Object, _notifications.Object),
            new CreateOrderCommandHandler(db, user.Object, _shipping, clock.Object, _notifications.Object));
    }

    private async Task<Guid> DeliveredOrder()
    {
        var db = As(_seller).Db;
        var category = new Category { Name = "C" };
        db.Categories.Add(category);
        db.Users.AddRange(
            new User { Id = _seller, Email = "s@test", FullName = "S" },
            new User { Id = _buyer, Email = "b@test", FullName = "B" },
            new User { Id = _admin, Email = "a@test", FullName = "A", Role = UserRole.Admin });
        foreach (var (id, owner) in new[] { (Guid.NewGuid(), _seller), (_address, _buyer) })
        {
            db.UserAddresses.Add(new UserAddress
            {
                Id = id, UserId = owner, RecipientName = "N", PhoneNumber = "0900000000",
                Province = "TP.HCM", District = "Quận 1", Ward = "W", StreetAddress = "1", IsDefault = true
            });
        }

        db.Products.Add(new Product
        {
            Id = _product, Name = "P", Description = "Original", SellingPrice = 100, OriginalPrice = 200,
            Status = ProductStatus.Active, Quantity = 1, SellerId = _seller, CategoryId = category.Id, Location = "HCM"
        });
        await db.SaveChangesAsync();

        var created = await As(_buyer).Create.Handle(
            new CreateOrderCommand(_product, 1, _address, DeliverySpeed.Standard, PaymentMethod.CashOnDelivery, null), default);
        await As(_seller).Actions.Handle(new ConfirmOrderCommand(created.Id, null), default);
        await As(_seller).Actions.Handle(new MarkPreparedCommand(created.Id), default);
        await As(_seller).Actions.Handle(
            new HandOverToCourierCommand(created.Id, "A", "0900000000", "GHN", null, null, null, null, null), default);
        await As(_buyer).Actions.Handle(new ConfirmDeliveredCommand(created.Id), default);
        return created.Id;
    }

    private async Task<Guid> Evidence(Guid orderId, Guid userId)
        => await TestAttachments.AddAsync(As(userId).Db, orderId, userId, AttachmentKinds.Evidence);

    private async Task<RequestReturnCommand> ReturnCommand(Guid orderId)
        => new(orderId, "Damaged", "Broken", [await Evidence(orderId, _buyer)], Account);

    private async Task<ProductStatus> ProductStatusNow()
        => (await As(_seller).Db.Products.FirstAsync(x => x.Id == _product)).Status;

    private OrderTimeoutProcessor Job(TimeSpan later)
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow.Add(later));
        return new OrderTimeoutProcessor(As(Guid.Empty).Db, clock.Object, _notifications.Object, new OrderPolicyOptions());
    }

    [Fact]
    public async Task ReturnFlow_EndsRefunded_AndHidesProduct()
    {
        var id = await DeliveredOrder();
        var requested = await As(_buyer).Actions.Handle(await ReturnCommand(id), default);
        requested.Status.Should().Be(nameof(OrderStatus.ReturnRequested));
        requested.Evidence.Should().HaveCount(1);

        await As(_seller).Actions.Handle(new AcceptReturnCommand(id), default);
        await FluentActions.Awaiting(() => As(_seller).Actions.Handle(new ConfirmReturnReceivedCommand(id), default))
            .Should().ThrowAsync<ConflictException>();
        await As(_buyer).Actions.Handle(new ShipReturnCommand(id, "GHN", "T1"), default);
        var returned = await As(_seller).Actions.Handle(new ConfirmReturnReceivedCommand(id), default);
        returned.PaymentStatus.Should().Be(nameof(PaymentStatus.RefundPending));
        (await ProductStatusNow()).Should().Be(ProductStatus.Reserved);

        var refunded = await As(_buyer).Actions.Handle(new ConfirmRefundCommand(id), default);
        refunded.Status.Should().Be(nameof(OrderStatus.Refunded));
        (await ProductStatusNow()).Should().Be(ProductStatus.Hidden);
    }

    [Fact]
    public async Task Return_IsRefusedAfterWindow_AndOnlyOnce()
    {
        var id = await DeliveredOrder();
        var late = await ReturnCommand(id);
        await FluentActions.Awaiting(() => As(_buyer, later: TimeSpan.FromDays(4)).Actions.Handle(late, default))
            .Should().ThrowAsync<ConflictException>();

        await As(_buyer).Actions.Handle(await ReturnCommand(id), default);
        await As(_buyer).Actions.Handle(new WithdrawReturnCommand(id), default);
        var again = await ReturnCommand(id);
        await FluentActions.Awaiting(() => As(_buyer).Actions.Handle(again, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task OpenDispute_StopsAutoComplete_AndSellerWinsMarksSold()
    {
        var id = await DeliveredOrder();
        var opened = await As(_buyer).Actions.Handle(
            new OpenDisputeCommand(id, "NotReceived", "Nothing", [await Evidence(id, _buyer)], Account), default);
        (await Job(TimeSpan.FromDays(10)).ProcessAsync(id, default)).Should().BeFalse();

        var resolve = new ResolveDisputeCommand(opened.Dispute!.Id, DisputeResolutions.SellerWins, "Proof of delivery");
        await FluentActions.Awaiting(() => As(_seller).Actions.Handle(resolve, default)).Should().ThrowAsync<ForbiddenException>();
        var done = await As(_admin, "Admin").Actions.Handle(resolve, default);

        done.Status.Should().Be(nameof(OrderStatus.Completed));
        (await ProductStatusNow()).Should().Be(ProductStatus.Sold);
        (await As(_admin, "Admin").Db.AuditLogs.CountAsync(x => x.OrderId == id)).Should().Be(1);
    }

    [Fact]
    public async Task RefundOnly_StaysDisputedUntilRefundConfirmed()
    {
        var id = await DeliveredOrder();
        var opened = await As(_buyer).Actions.Handle(
            new OpenDisputeCommand(id, "Counterfeit", "Fake", [await Evidence(id, _buyer)], Account), default);

        var decided = await As(_admin, "Admin").Actions.Handle(
            new ResolveDisputeCommand(opened.Dispute!.Id, DisputeResolutions.RefundOnly, "Fake item"), default);
        decided.Status.Should().Be(nameof(OrderStatus.Disputed));
        decided.PaymentStatus.Should().Be(nameof(PaymentStatus.RefundPending));

        var refunded = await As(_buyer).Actions.Handle(new ConfirmRefundCommand(id), default);
        refunded.Status.Should().Be(nameof(OrderStatus.Refunded));
        (await ProductStatusNow()).Should().Be(ProductStatus.Hidden);
    }

    [Fact]
    public async Task Job_EscalatesSilentSeller_AndExpiresUnshippedReturn()
    {
        var id = await DeliveredOrder();
        await As(_buyer).Actions.Handle(await ReturnCommand(id), default);
        (await Job(TimeSpan.FromHours(49)).ProcessAsync(id, default)).Should().BeTrue();
        var db = As(_buyer).Db;
        (await db.Orders.FirstAsync(x => x.Id == id)).Status.Should().Be(OrderStatus.Disputed);

        var dispute = await db.Disputes.FirstAsync(x => x.OrderId == id);
        await As(_admin, "Admin").Actions.Handle(
            new ResolveDisputeCommand(dispute.Id, DisputeResolutions.ReturnAndRefund, "Return it"), default);
        (await Job(TimeSpan.FromDays(6)).ProcessAsync(id, default)).Should().BeTrue();

        (await As(_buyer).Db.Orders.FirstAsync(x => x.Id == id)).Status.Should().Be(OrderStatus.Completed);
        (await ProductStatusNow()).Should().Be(ProductStatus.Sold);
    }

    [Fact]
    public async Task AdminActingForSeller_NeedsReason()
    {
        var id = await DeliveredOrder();
        await As(_buyer).Actions.Handle(await ReturnCommand(id), default);

        await FluentActions.Awaiting(() => As(_admin, "Admin").Actions.Handle(new AcceptReturnCommand(id), default))
            .Should().ThrowAsync<PassDo.Application.Common.Exceptions.ValidationException>();
        await As(_admin, "Admin", "Seller unreachable").Actions.Handle(new AcceptReturnCommand(id), default);

        (await As(_admin, "Admin").Db.AuditLogs.SingleAsync(x => x.OrderId == id)).Reason.Should().Be("Seller unreachable");
    }
}
