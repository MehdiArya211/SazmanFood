using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <inheritdoc />
    public partial class mig_14050924 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Constants",
                columns: new[] { "Id", "CreateDate", "IsDeleted", "LastEditDate", "LastEditUserId", "RegDate", "RegUserId", "Title", "Type", "Value" },
                values: new object[] { 12L, new DateTime(2022, 7, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), false, null, null, null, null, "خروج خودکار پس از بی‌فعالیتی", 11, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Constants",
                keyColumn: "Id",
                keyValue: 12L);
        }
    }
}
