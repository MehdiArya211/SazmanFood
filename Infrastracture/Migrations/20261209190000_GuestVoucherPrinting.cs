using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261209190000_GuestVoucherPrinting")]
public sealed class GuestVoucherPrinting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "GuestPrintMode", table: "GuestExtraFoodRequests", type: "int", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "GuestBulkPrintedAtUtc", table: "GuestExtraFoodRequests", type: "datetime2", nullable: true);

        migrationBuilder.CreateTable(name: "GuestVoucherOrgPrefixes", columns: table => new
        {
            OrgId = table.Column<int>(type: "int", nullable: false),
            Prefix = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false)
        }, constraints: table => table.PrimaryKey("PK_GuestVoucherOrgPrefixes", x => x.OrgId));
        migrationBuilder.CreateIndex(name: "IX_GuestVoucherOrgPrefixes_Prefix", table: "GuestVoucherOrgPrefixes", column: "Prefix", unique: true);

        migrationBuilder.CreateTable(name: "GuestVoucherCodes", columns: table => new
        {
            Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
            RequestId = table.Column<long>(type: "bigint", nullable: false),
            ServiceDate = table.Column<DateTime>(type: "date", nullable: false),
            Code = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false),
            IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
            ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
            RedeemedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
            KioskId = table.Column<int>(type: "int", nullable: true),
            IssuedByUserId = table.Column<long>(type: "bigint", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_GuestVoucherCodes", x => x.Id);
            table.ForeignKey("FK_GuestVoucherCodes_GuestExtraFoodRequests_RequestId", x => x.RequestId,
                "GuestExtraFoodRequests", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex(name: "IX_GuestVoucherCodes_Code_ServiceDate", table: "GuestVoucherCodes", columns: new[] { "Code", "ServiceDate" }, unique: true);
        migrationBuilder.CreateIndex(name: "IX_GuestVoucherCodes_RequestId", table: "GuestVoucherCodes", column: "RequestId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "GuestVoucherCodes");
        migrationBuilder.DropTable(name: "GuestVoucherOrgPrefixes");
        migrationBuilder.DropColumn(name: "GuestPrintMode", table: "GuestExtraFoodRequests");
        migrationBuilder.DropColumn(name: "GuestBulkPrintedAtUtc", table: "GuestExtraFoodRequests");
    }
}
