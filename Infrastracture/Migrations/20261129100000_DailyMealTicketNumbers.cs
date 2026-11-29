using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261129100000_DailyMealTicketNumbers")]
    public partial class DailyMealTicketNumbers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FoodReserveDetails_TicketNumber",
                table: "FoodReserveDetails");

            migrationBuilder.DropSequence(
                name: "FoodTicketNumberSequence",
                schema: "dbo");

            migrationBuilder.AddColumn<DateTime>(
                name: "TicketDate",
                table: "FoodReserveDetails",
                type: "date",
                nullable: true);

            // اگر مایگریشن شماره سراسری قبلاً اجرا شده باشد، شماره ژتون‌های چاپ‌شده
            // بر اساس تاریخ و وعده از نو مرتب می‌شوند تا هر گروه از ۱ شروع شود.
            migrationBuilder.Sql("""
                WITH RankedTickets AS
                (
                    SELECT
                        d.Id,
                        TicketDate = CONVERT(date, DATEADD(day, [day].Code - 1, r.WeekStartDate)),
                        d.MealId,
                        DailyNumber = ROW_NUMBER() OVER
                        (
                            PARTITION BY
                                CONVERT(date, DATEADD(day, [day].Code - 1, r.WeekStartDate)),
                                d.MealId
                            ORDER BY COALESCE(d.TicketNumber, d.Id), d.Id
                        )
                    FROM dbo.FoodReserveDetails AS d
                    INNER JOIN dbo.FoodReserves AS r ON r.Id = d.FoodReserveId
                    INNER JOIN dbo.Days AS [day] ON [day].Id = d.DayId
                    WHERE d.PrintCount > 0 OR d.TicketNumber IS NOT NULL
                )
                UPDATE d
                SET d.TicketDate = ranked.TicketDate,
                    d.TicketNumber = ranked.DailyNumber
                FROM dbo.FoodReserveDetails AS d
                INNER JOIN RankedTickets AS ranked ON ranked.Id = d.Id;
                """);

            migrationBuilder.CreateTable(
                name: "FoodTicketNumberCounters",
                schema: "dbo",
                columns: table => new
                {
                    TicketDate = table.Column<DateTime>(type: "date", nullable: false),
                    MealId = table.Column<long>(type: "bigint", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "PK_FoodTicketNumberCounters",
                        x => new { x.TicketDate, x.MealId });
                });

            migrationBuilder.Sql("""
                INSERT INTO dbo.FoodTicketNumberCounters (TicketDate, MealId, LastNumber)
                SELECT TicketDate, MealId, MAX(TicketNumber)
                FROM dbo.FoodReserveDetails
                WHERE TicketDate IS NOT NULL AND TicketNumber IS NOT NULL
                GROUP BY TicketDate, MealId;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_FoodReserveDetails_TicketDate_MealId_TicketNumber",
                table: "FoodReserveDetails",
                columns: new[] { "TicketDate", "MealId", "TicketNumber" },
                unique: true,
                filter: "[TicketNumber] IS NOT NULL AND [TicketDate] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FoodReserveDetails_TicketDate_MealId_TicketNumber",
                table: "FoodReserveDetails");

            migrationBuilder.Sql("""
                WITH RankedTickets AS
                (
                    SELECT Id, GlobalNumber = ROW_NUMBER() OVER
                    (
                        ORDER BY TicketDate, MealId, TicketNumber, Id
                    )
                    FROM dbo.FoodReserveDetails
                    WHERE TicketNumber IS NOT NULL
                )
                UPDATE d
                SET TicketNumber = ranked.GlobalNumber
                FROM dbo.FoodReserveDetails AS d
                INNER JOIN RankedTickets AS ranked ON ranked.Id = d.Id;
                """);

            migrationBuilder.DropTable(
                name: "FoodTicketNumberCounters",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "TicketDate",
                table: "FoodReserveDetails");

            migrationBuilder.CreateSequence<long>(
                name: "FoodTicketNumberSequence",
                schema: "dbo",
                startValue: 1L);

            migrationBuilder.Sql("""
                DECLARE @next bigint = ISNULL((SELECT MAX(TicketNumber) FROM dbo.FoodReserveDetails), 0) + 1;
                DECLARE @sql nvarchar(200) =
                    N'ALTER SEQUENCE dbo.FoodTicketNumberSequence RESTART WITH ' + CONVERT(nvarchar(30), @next);
                EXEC sp_executesql @sql;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_FoodReserveDetails_TicketNumber",
                table: "FoodReserveDetails",
                column: "TicketNumber",
                unique: true,
                filter: "[TicketNumber] IS NOT NULL");
        }
    }
}