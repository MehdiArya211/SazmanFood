using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Infrastracture.Migrations
{
    /// <inheritdoc />
    public partial class mig_x232 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Constants",
                columns: new[] { "Id", "CreateDate", "IsDeleted", "LastEditDate", "LastEditUserId", "RegDate", "RegUserId", "Title", "Type", "Value" },
                values: new object[,]
                {
                    { 13L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "پیام ژتون دریافت‌شده در ورود با چهره", 12, null },
                    { 14L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "آدرس پایه API نرم‌افزار تخلیه (مدیریت یکپارچه دستگاه‌ها)", 13, null },
                    { 15L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "نام کاربری API نرم‌افزار تخلیه", 14, null },
                    { 16L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "رمز عبور API نرم‌افزار تخلیه", 15, null },
                    { 17L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "پیام نبود رزرو وعده جاری در ورود با چهره", 16, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 13L);

            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 14L);

            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 15L);

            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 16L);

            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 17L);
        }
    }
}
