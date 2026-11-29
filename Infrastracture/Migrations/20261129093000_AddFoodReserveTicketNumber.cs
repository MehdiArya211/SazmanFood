using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261129093000_AddFoodReserveTicketNumber")]
    public partial class AddFoodReserveTicketNumber : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence<long>(
                name: "FoodTicketNumberSequence",
                schema: "dbo",
                startValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "TicketNumber",
                table: "FoodReserveDetails",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FoodReserveDetails_TicketNumber",
                table: "FoodReserveDetails",
                column: "TicketNumber",
                unique: true,
                filter: "[TicketNumber] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FoodReserveDetails_TicketNumber",
                table: "FoodReserveDetails");

            migrationBuilder.DropColumn(
                name: "TicketNumber",
                table: "FoodReserveDetails");

            migrationBuilder.DropSequence(
                name: "FoodTicketNumberSequence",
                schema: "dbo");
        }
    }
}