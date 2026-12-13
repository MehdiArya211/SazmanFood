using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261213071000_SetSettingsMenuIcon")]
    public partial class SetSettingsMenuIcon : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE dbo.Menus
                SET MaterialIcon = N'settings'
                WHERE LOWER(ISNULL(Area, N'')) = N'shared'
                  AND LOWER(ISNULL(Controller, N'')) = N'constants'
                  AND LOWER(ISNULL(Action, N'')) = N'index'
                  AND IsDeleted = 0;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Keep the selected icon if the migration is rolled back.
        }
    }
}
