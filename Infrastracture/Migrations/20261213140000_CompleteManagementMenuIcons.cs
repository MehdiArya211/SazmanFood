using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261213140000_CompleteManagementMenuIcons")]
public sealed class CompleteManagementMenuIcons : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE dbo.Menus
            SET MaterialIcon = N'settings_suggest'
            WHERE ParentId IS NULL
              AND Title = N'امکانات مدیریتی'
              AND ISNULL(IsDeleted, 0) = 0
              AND (NULLIF(LTRIM(RTRIM(MaterialIcon)), N'') IS NULL OR MaterialIcon = N'account_circle');

            UPDATE dbo.Menus
            SET MaterialIcon = N'settings'
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'shared'
              AND LOWER(ISNULL(Controller, N'')) = N'constants'
              AND LOWER(ISNULL(Action, N'')) = N'index'
              AND ISNULL(IsDeleted, 0) = 0
              AND NULLIF(LTRIM(RTRIM(MaterialIcon)), N'') IS NULL;

            UPDATE dbo.Menus
            SET MaterialIcon = CASE
                WHEN LOWER(ISNULL(Controller, N'')) = N'users' THEN N'people'
                WHEN LOWER(ISNULL(Controller, N'')) = N'menus' THEN N'menu_book'
                WHEN LOWER(ISNULL(Controller, N'')) = N'roles' THEN N'manage_accounts'
            END
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'authsystem'
              AND LOWER(ISNULL(Action, N'')) = N'index'
              AND LOWER(ISNULL(Controller, N'')) IN (N'users', N'menus', N'roles')
              AND ParentId = 2
              AND ISNULL(IsDeleted, 0) = 0
              AND NULLIF(LTRIM(RTRIM(MaterialIcon)), N'') IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep configured menu icons when rolling back application code.
    }
}
