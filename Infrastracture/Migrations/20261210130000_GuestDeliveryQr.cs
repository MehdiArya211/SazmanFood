using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261210130000_GuestDeliveryQr")]
public sealed class GuestDeliveryQr : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "GuestBulkDeliveryKeyHash", table: "GuestExtraFoodRequests", type: "nvarchar(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "GuestBulkDeliveredAtUtc", table: "GuestExtraFoodRequests", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>(name: "DeliveryKeyHash", table: "GuestVoucherCodes", type: "nvarchar(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "DeliveredAtUtc", table: "GuestVoucherCodes", type: "datetime2", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "GuestBulkDeliveryKeyHash", table: "GuestExtraFoodRequests");
        migrationBuilder.DropColumn(name: "GuestBulkDeliveredAtUtc", table: "GuestExtraFoodRequests");
        migrationBuilder.DropColumn(name: "DeliveryKeyHash", table: "GuestVoucherCodes");
        migrationBuilder.DropColumn(name: "DeliveredAtUtc", table: "GuestVoucherCodes");
    }
}
