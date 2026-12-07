using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261207100000_RegisterFoodInvoiceMenu")]
public sealed class RegisterFoodInvoiceMenu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;
            SELECT TOP (1) @MenuId = Id FROM dbo.Menus
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'showreservemanagment'
              AND LOWER(LTRIM(RTRIM(ISNULL(Controller, N'')))) = N'showreserve'
              AND LOWER(LTRIM(RTRIM(ISNULL(Action, N'')))) = N'index'
              AND IsDeleted = 0
            ORDER BY Id;

            IF @MenuId IS NULL
            BEGIN
                INSERT INTO dbo.Menus
                    (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                     NeedReAuthorize, Area, Controller, Action, Description, CreateDate, IsDeleted)
                VALUES
                    (N'پرینت فاکتور', NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL), 0) + 1,
                     N'print', 1, 1, 1, 0, N'ShowReserveManagment', N'ShowReserve', N'Index',
                     N'مشاهدهٔ صفحهٔ فاکتور؛ مجوز چاپ ژتون به روش ورود و سیاست چاپ وابسته است.',
                     SYSDATETIME(), 0);
                SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            -- Never grant this menu to MealBooker (7) or other roles automatically.
            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 1)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId = 1 AND MenuId = @MenuId)
                INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (1, @MenuId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve menu grants that an administrator may have edited after deployment.
    }
}
