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

public class ProductOrderReservationTests
{
    private sealed class UniqueIndexViolationDbContext : PassDoDbContext
    {
        public UniqueIndexViolationDbContext(
            DbContextOptions<PassDoDbContext> options,
            ICurrentUserService currentUserService,
            IDateTimeProvider dateTimeProvider)
            : base(options, currentUserService, dateTimeProvider)
        {
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => throw new DbUpdateException(
                "Simulated unique index violation",
                new Exception("UX_Orders_OneActivePerProduct"));
    }

    private static (PassDoDbContext Db, Mock<ICurrentUserService> CurrentUser, Mock<IDateTimeProvider> Clock) CreateDb(
        string dbName,
        Guid userId)
    {
        var options = new DbContextOptionsBuilder<PassDoDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(x => x.UserId).Returns(userId);
        currentUser.Setup(x => x.IsAuthenticated).Returns(true);
        currentUser.Setup(x => x.Role).Returns("User");

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        return (new PassDoDbContext(options, currentUser.Object, clock.Object), currentUser, clock);
    }

    private static async Task SeedUsersAddressesAndProduct(
        PassDoDbContext db,
        Guid sellerId,
        Guid buyerId,
        Guid? secondBuyerId,
        Guid productId,
        ProductStatus productStatus,
        int productQty,
        Guid buyerShippingAddressId,
        Guid? secondBuyerShippingAddressId)
    {
        db.Users.Add(new User
        {
            Id = sellerId,
            Email = "seller@test.com",
            FullName = "Seller",
            PasswordHash = "x",
            CreatedAt = DateTime.UtcNow
        });

        db.Users.Add(new User
        {
            Id = buyerId,
            Email = "buyer@test.com",
            FullName = "Buyer",
            PasswordHash = "x",
            CreatedAt = DateTime.UtcNow
        });

        if (secondBuyerId.HasValue)
        {
            db.Users.Add(new User
            {
                Id = secondBuyerId.Value,
                Email = "buyer2@test.com",
                FullName = "Buyer2",
                PasswordHash = "x",
                CreatedAt = DateTime.UtcNow
            });
        }

        db.UserAddresses.Add(new UserAddress
        {
            UserId = sellerId,
            RecipientName = "Seller",
            PhoneNumber = "0900000000",
            Province = "HCM",
            District = "District 1",
            Ward = "Ward 1",
            StreetAddress = "1 Seller St",
            IsDefault = true,
            CreatedAt = DateTime.UtcNow
        });

        db.UserAddresses.Add(new UserAddress
        {
            Id = buyerShippingAddressId,
            UserId = buyerId,
            RecipientName = "Buyer",
            PhoneNumber = "0900000001",
            Province = "HCM",
            District = "District 1",
            Ward = "Ward 2",
            StreetAddress = "2 Buyer St",
            IsDefault = true,
            CreatedAt = DateTime.UtcNow
        });

        if (secondBuyerId.HasValue && secondBuyerShippingAddressId.HasValue)
        {
            db.UserAddresses.Add(new UserAddress
            {
                Id = secondBuyerShippingAddressId.Value,
                UserId = secondBuyerId.Value,
                RecipientName = "Buyer2",
                PhoneNumber = "0900000002",
                Province = "HCM",
                District = "District 1",
                Ward = "Ward 3",
                StreetAddress = "3 Buyer2 St",
                IsDefault = true,
                CreatedAt = DateTime.UtcNow
            });
        }

        db.Products.Add(new Product
        {
            Id = productId,
            Name = "Item",
            Description = "desc",
            SellingPrice = 100,
            OriginalPrice = 200,
            Condition = ProductCondition.New,
            Status = productStatus,
            Location = "HCM",
            Quantity = productQty,
            CategoryId = Guid.NewGuid(),
            SellerId = sellerId,
            AcceptedPaymentOption = AcceptedPaymentOption.CashOnDelivery,
            AllowedDeliverySpeeds = "Standard,Intercity",
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task CreateOrder_OnActive_SetsProductReserved()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, currentUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Active,
            productQty: 10,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();

        var handler = new CreateOrderCommandHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);
        await handler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        var reloaded = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        reloaded.Status.Should().Be(ProductStatus.Reserved);
    }

    [Fact]
    public async Task CreateOrder_Throws_WhenProductNotActive()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, currentUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Reserved,
            productQty: 10,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();
        var handler = new CreateOrderCommandHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);

        var act = async () => await handler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*not available*");
    }

    [Fact]
    public async Task CreateOrder_Throws_WhenAnotherNonTerminalOrderExists_ForSameProduct()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyer1Id = Guid.NewGuid();
        var buyer2Id = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyer1AddressId = Guid.NewGuid();
        var buyer2AddressId = Guid.NewGuid();

        var (db1, currentUser1, clock1) = CreateDb(dbName, buyer1Id);
        await SeedUsersAddressesAndProduct(
            db1,
            sellerId,
            buyer1Id,
            secondBuyerId: buyer2Id,
            productId,
            ProductStatus.Active,
            productQty: 10,
            buyer1AddressId,
            buyer2AddressId);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();

        var handler1 = new CreateOrderCommandHandler(db1, currentUser1.Object, shipping, clock1.Object, notifications.Object);
        await handler1.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyer1AddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        // Simulate an edge case where the product was set back to Active while an order is still non-terminal.
        var product = await db1.Products.FirstAsync(x => x.Id == productId);
        product.Status = ProductStatus.Active;
        await db1.SaveChangesAsync();

        var (db2, currentUser2, clock2) = CreateDb(dbName, buyer2Id);
        var handler2 = new CreateOrderCommandHandler(db2, currentUser2.Object, shipping, clock2.Object, notifications.Object);

        var act = async () => await handler2.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyer2AddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*active order*");
    }

    [Fact]
    public async Task CreateOrder_MapsUniqueIndexViolation_ToConflict()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        // Seed with normal context first (the throwing context would break seeding).
        var (seedDb, _, _) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            seedDb,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Active,
            productQty: 10,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        // Then run the handler with a context that simulates a unique index violation on SaveChangesAsync.
        var options = new DbContextOptionsBuilder<PassDoDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(x => x.UserId).Returns(buyerId);
        currentUser.Setup(x => x.IsAuthenticated).Returns(true);
        currentUser.Setup(x => x.Role).Returns("User");

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        var db = new UniqueIndexViolationDbContext(options, currentUser.Object, clock.Object);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();
        var handler = new CreateOrderCommandHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);

        var act = async () => await handler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*active order*");
    }

    [Fact]
    public async Task CancelOrder_RestoresProductToActive()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, currentUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Active,
            productQty: 2,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();

        var createHandler = new CreateOrderCommandHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);
        var created = await createHandler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        var actionHandler = new OrderActionHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);
        await actionHandler.Handle(new CancelOrderCommand(created.Id, "changed mind"), CancellationToken.None);

        var reloaded = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        reloaded.Status.Should().Be(ProductStatus.Active);
    }

    [Fact]
    public async Task ConfirmDelivered_KeepsProductReserved_AndComplete_SetsProductSold()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, currentUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Active,
            productQty: 10,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();

        var createHandler = new CreateOrderCommandHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);
        var created = await createHandler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        var before = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        before.Quantity.Should().BeGreaterThan(0);
        before.Status.Should().Be(ProductStatus.Reserved);

        var order = await db.Orders.FirstAsync(x => x.Id == created.Id);
        order.Status = OrderStatus.Shipping;
        await db.SaveChangesAsync();

        var actionHandler = new OrderActionHandler(db, currentUser.Object, shipping, clock.Object, notifications.Object);
        await actionHandler.Handle(new ConfirmDeliveredCommand(created.Id), CancellationToken.None);

        // BR-PRD-04: still Reserved after Delivered.
        var delivered = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        delivered.Status.Should().Be(ProductStatus.Reserved);

        await actionHandler.Handle(new CompleteOrderCommand(created.Id), CancellationToken.None);

        var reloaded = await db.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        reloaded.Status.Should().Be(ProductStatus.Sold);
    }

    [Fact]
    public async Task ConfirmDelivered_ByCurrentSeller_IsForbidden()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, buyerUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db, sellerId, buyerId, secondBuyerId: null, productId, ProductStatus.Active,
            productQty: 1, buyerAddressId, secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();
        var created = await new CreateOrderCommandHandler(db, buyerUser.Object, shipping, clock.Object, notifications.Object)
            .Handle(new CreateOrderCommand(productId, 1, buyerAddressId, DeliverySpeed.Standard, PaymentMethod.CashOnDelivery, null), CancellationToken.None);

        var order = await db.Orders.FirstAsync(x => x.Id == created.Id);
        order.Status = OrderStatus.Shipping;
        await db.SaveChangesAsync();

        var (sellerDb, sellerUser, sellerClock) = CreateDb(dbName, sellerId);
        var sellerHandler = new OrderActionHandler(sellerDb, sellerUser.Object, shipping, sellerClock.Object, notifications.Object);

        await FluentActions.Awaiting(() => sellerHandler.Handle(new ConfirmDeliveredCommand(created.Id), CancellationToken.None))
            .Should().ThrowAsync<PassDo.Application.Common.Exceptions.ForbiddenException>();

        (await sellerDb.Orders.AsNoTracking().FirstAsync(x => x.Id == created.Id)).Status.Should().Be(OrderStatus.Shipping);
    }

    [Fact]
    public async Task ConfirmPayment_WithoutProof_IsRejected_AndWithProof_Succeeds()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (db, buyerUser, clock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            db, sellerId, buyerId, secondBuyerId: null, productId, ProductStatus.Active,
            productQty: 1, buyerAddressId, secondBuyerShippingAddressId: null);

        var seller = await db.Users.FirstAsync(x => x.Id == sellerId);
        var product = await db.Products.FirstAsync(x => x.Id == productId);
        var bank = new UserBankAccount
        {
            UserId = sellerId, BankName = "VCB", AccountNumber = "0123456789", AccountHolderName = "Seller"
        };
        db.UserBankAccounts.Add(bank);
        product.BankAccountId = bank.Id;
        product.AcceptedPaymentOption = AcceptedPaymentOption.Both;
        await db.SaveChangesAsync();

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();
        var created = await new CreateOrderCommandHandler(db, buyerUser.Object, shipping, clock.Object, notifications.Object)
            .Handle(new CreateOrderCommand(productId, 1, buyerAddressId, DeliverySpeed.Standard, PaymentMethod.BankTransfer, null), CancellationToken.None);

        var (sellerDb, sellerUser, sellerClock) = CreateDb(dbName, sellerId);
        var sellerHandler = new OrderActionHandler(sellerDb, sellerUser.Object, shipping, sellerClock.Object, notifications.Object);

        // BR-PAY-04: Unpaid, no proof => 409.
        await FluentActions.Awaiting(() => sellerHandler.Handle(new ConfirmPaymentCommand(created.Id, null), CancellationToken.None))
            .Should().ThrowAsync<PassDo.Application.Common.Exceptions.ConflictException>();

        var buyerHandler = new OrderActionHandler(db, buyerUser.Object, shipping, clock.Object, notifications.Object);
        await buyerHandler.Handle(new UploadPaymentProofCommand(created.Id, await TestAttachments.AddAsync(db, created.Id, buyerId)), CancellationToken.None);

        var (sellerDb2, sellerUser2, sellerClock2) = CreateDb(dbName, sellerId);
        var sellerHandler2 = new OrderActionHandler(sellerDb2, sellerUser2.Object, shipping, sellerClock2.Object, notifications.Object);
        var result = await sellerHandler2.Handle(new ConfirmPaymentCommand(created.Id, null), CancellationToken.None);
        result.Status.Should().Be(OrderStatus.PendingSellerConfirmation.ToString());
        result.PaymentStatus.Should().Be(PaymentStatus.Paid.ToString());
    }

    [Fact]
    public async Task FailDelivery_RestoresProductToActive_AndRestoresQuantity()
    {
        var dbName = Guid.NewGuid().ToString();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var buyerAddressId = Guid.NewGuid();

        var (buyerDb, buyerUser, buyerClock) = CreateDb(dbName, buyerId);
        await SeedUsersAddressesAndProduct(
            buyerDb,
            sellerId,
            buyerId,
            secondBuyerId: null,
            productId,
            ProductStatus.Active,
            productQty: 2,
            buyerAddressId,
            secondBuyerShippingAddressId: null);

        var shipping = new ShippingCalculator(Options.Create(new ShippingOptions()));
        var notifications = new Mock<INotificationService>();

        var createHandler = new CreateOrderCommandHandler(buyerDb, buyerUser.Object, shipping, buyerClock.Object, notifications.Object);
        var created = await createHandler.Handle(
            new CreateOrderCommand(
                productId,
                1,
                buyerAddressId,
                DeliverySpeed.Standard,
                PaymentMethod.CashOnDelivery,
                null),
            CancellationToken.None);

        var afterCreate = await buyerDb.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        afterCreate.Status.Should().Be(ProductStatus.Reserved);
        afterCreate.Quantity.Should().Be(1);

        var (sellerDb, sellerUser, sellerClock) = CreateDb(dbName, sellerId);
        var order = await sellerDb.Orders.FirstAsync(x => x.Id == created.Id);
        order.Status = OrderStatus.Shipping;
        await sellerDb.SaveChangesAsync();

        var actionHandler = new OrderActionHandler(sellerDb, sellerUser.Object, shipping, sellerClock.Object, notifications.Object);
        await actionHandler.Handle(new FailDeliveryCommand(created.Id, "delivery failed"), CancellationToken.None);

        var reloaded = await sellerDb.Products.AsNoTracking().FirstAsync(x => x.Id == productId);
        reloaded.Status.Should().Be(ProductStatus.Active);
        reloaded.Quantity.Should().Be(2);
    }
}

