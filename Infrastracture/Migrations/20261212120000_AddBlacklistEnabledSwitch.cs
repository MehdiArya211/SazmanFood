using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261212120000_AddBlacklistEnabledSwitch")]
public sealed class AddBlacklistEnabledSwitch : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsEnabled",
            table: "FoodBlacklistSettings",
            type: "bit",
            nullable: false,
            defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "IsEnabled", table: "FoodBlacklistSettings");
    }
}
