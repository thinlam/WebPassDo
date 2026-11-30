using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PassDo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttachmentsRefundAndDeadlines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AutoCompleteAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HandoverDueAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentDueAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PrepareDueAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundAccountHolder",
                table: "Orders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundAccountNumber",
                table: "Orders",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundBankName",
                table: "Orders",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SellerConfirmDueAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RefundProofSentAt",
                table: "OrderPayments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundProofUrl",
                table: "OrderPayments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Attachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploaderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Attachments_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attachments_OrderId",
                table: "Attachments",
                column: "OrderId");

            // Backfill deadlines for orders already in flight (OQ-16). Active orders get a full
            // window from now so the first job run does not cancel them all at once.
            // Defaults mirror OrderPolicyOptions.
            migrationBuilder.Sql(@"
UPDATE Orders SET PaymentDueAt       = DATEADD(hour, 24, SYSUTCDATETIME()) WHERE [Status] = N'AwaitingPayment';
UPDATE Orders SET SellerConfirmDueAt = DATEADD(hour, 48, SYSUTCDATETIME()) WHERE [Status] = N'PendingSellerConfirmation';
UPDATE Orders SET PrepareDueAt       = DATEADD(day, 3, SYSUTCDATETIME())   WHERE [Status] = N'Preparing';
UPDATE Orders SET HandoverDueAt      = DATEADD(day, 3, SYSUTCDATETIME())   WHERE [Status] = N'ReadyForShipment';
UPDATE Orders SET AutoCompleteAt     = DATEADD(day, 3, COALESCE(DeliveredAt, SYSUTCDATETIME())) WHERE [Status] = N'Delivered';
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attachments");

            migrationBuilder.DropColumn(
                name: "AutoCompleteAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "HandoverDueAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentDueAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PrepareDueAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RefundAccountHolder",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RefundAccountNumber",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RefundBankName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SellerConfirmDueAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RefundProofSentAt",
                table: "OrderPayments");

            migrationBuilder.DropColumn(
                name: "RefundProofUrl",
                table: "OrderPayments");
        }
    }
}
