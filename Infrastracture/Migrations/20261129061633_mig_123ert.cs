using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <inheritdoc />
    public partial class mig_123ert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FoodReserveDetails_TicketDate_MealId_TicketNumber",
                table: "FoodReserveDetails");

            migrationBuilder.AlterColumn<DateTime>(
                name: "TicketDate",
                table: "FoodReserveDetails",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "date",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "TicketDate",
                table: "FoodReserveDetails",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FoodReserveDetails_TicketDate_MealId_TicketNumber",
                table: "FoodReserveDetails",
                columns: new[] { "TicketDate", "MealId", "TicketNumber" },
                unique: true,
                filter: "[TicketNumber] IS NOT NULL AND [TicketDate] IS NOT NULL");
        }
    }
}
