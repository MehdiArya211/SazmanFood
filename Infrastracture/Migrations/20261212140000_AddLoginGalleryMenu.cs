using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261212140000_AddLoginGalleryMenu")]
public sealed class AddLoginGalleryMenu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;
            SELECT TOP (1) @MenuId = Id
            FROM dbo.Menus
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'admin'
              AND LOWER(LTRIM(RTRIM(ISNULL(Controller, N'')))) = N'logingallery'
              AND LOWER(LTRIM(RTRIM(ISNULL(Action, N'')))) = N'index'
              AND IsDeleted = 0
            ORDER BY Id;

            IF @MenuId IS NULL
            BEGIN
                INSERT INTO dbo.Menus
                    (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                     NeedReAuthorize, Area, Controller, Action, Parameters, Description,
                     RegUserId, LastEditUserId, RegDate, LastEditDate, CreateDate, IsDeleted)
                VALUES
                    (N'مدیریت تصاویر صفحه ورود', 2,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId = 2), 0) + 1,
                     N'collections', 1, 1, 1, 0, N'Admin', N'LoginGallery', N'Index', NULL,
                     N'بارگذاری، ویرایش و حذف تصاویر نمایش داده شده در صفحه ورود',
                     NULL, NULL, NULL, NULL, SYSDATETIME(), 0);
                SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            UPDATE dbo.Menus
            SET Title = N'مدیریت تصاویر صفحه ورود', ParentId = 2, ShowInMenu = 1,
                IsEnabled = 1, HasLink = 1, MaterialIcon = N'collections', IsDeleted = 0
            WHERE Id = @MenuId;

            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 1)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId = 1 AND MenuId = @MenuId)
                INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (1, @MenuId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep menu permissions when rolling back application code.
    }
}
