using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PassDo.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// BR-PRD-07: a Delivered order still holds the product (Sold happens at Completed),
    /// so the one-active-order-per-product index must include Delivered.
    /// Raw SQL only; the model snapshot is unchanged (the index is not modelled in EF).
    /// </summary>
    [DbContext(typeof(PassDoDbContext))]
    [Migration("20261119000000_ExtendActiveOrderIndexWithDelivered")]
    public partial class ExtendActiveOrderIndexWithDelivered : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Orders_OneActivePerProduct' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    DROP INDEX [UX_Orders_OneActivePerProduct] ON [dbo].[Orders];

CREATE UNIQUE INDEX UX_Orders_OneActivePerProduct
ON Orders(ProductId)
WHERE IsDeleted = 0 AND [Status] IN (
    N'AwaitingPayment',
    N'PendingSellerConfirmation',
    N'Preparing',
    N'ReadyForShipment',
    N'Shipping',
    N'Delivered'
);
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Orders_OneActivePerProduct' AND object_id = OBJECT_ID(N'[dbo].[Orders]'))
    DROP INDEX [UX_Orders_OneActivePerProduct] ON [dbo].[Orders];

CREATE UNIQUE INDEX UX_Orders_OneActivePerProduct
ON Orders(ProductId)
WHERE IsDeleted = 0 AND [Status] IN (
    N'AwaitingPayment',
    N'PendingSellerConfirmation',
    N'Preparing',
    N'ReadyForShipment',
    N'Shipping'
);
");
        }
    }
}
