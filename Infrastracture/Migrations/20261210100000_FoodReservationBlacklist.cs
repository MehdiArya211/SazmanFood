using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261210100000_FoodReservationBlacklist")]
public sealed class FoodReservationBlacklistMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "FoodReservationBlacklists", columns: table => new
        {
            UserId = table.Column<long>(type: "bigint", nullable: false),
            ResetAfterDetailId = table.Column<long>(type: "bigint", nullable: false),
            BlockedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
        }, constraints: table => table.PrimaryKey("PK_FoodReservationBlacklists", x => x.UserId));
        migrationBuilder.CreateTable(name: "FoodBlacklistSettings", columns: table => new
        {
            Id = table.Column<int>(type: "int", nullable: false),
            Threshold = table.Column<int>(type: "int", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_FoodBlacklistSettings", x => x.Id));
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "FoodReservationBlacklists");
        migrationBuilder.DropTable(name: "FoodBlacklistSettings");
    }
}
