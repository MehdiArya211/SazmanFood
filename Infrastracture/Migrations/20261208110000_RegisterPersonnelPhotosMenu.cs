using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261208110000_RegisterPersonnelPhotosMenu")]
public sealed class RegisterPersonnelPhotosMenu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;

            SELECT TOP (1) @MenuId = Id
            FROM dbo.Menus
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'admin'
              AND LOWER(LTRIM(RTRIM(ISNULL(Controller, N'')))) = N'personnelphotos'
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
                    (N'ثبت عکس پرسنل', NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL), 0) + 1,
                     N'photo_camera', 1, 1, 1, 0, N'Admin', N'PersonnelPhotos', N'Index', NULL,
                     N'ثبت یک‌باره عکس توسط رزروکننده و مشاهده گزارش توسط مدیر سامانه',
                     NULL, NULL, NULL, NULL, SYSDATETIME(), 0);
                SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            UPDATE dbo.Menus
            SET Title = N'ثبت عکس پرسنل',
                ShowInMenu = 1,
                IsEnabled = 1,
                HasLink = 1,
                MaterialIcon = N'photo_camera',
                IsDeleted = 0
            WHERE Id = @MenuId;

            -- این منو فقط برای مدیر سامانه و نقش رزروکنندهٔ غذا نمایش داده شود.
            DELETE FROM dbo.RoleMenus
            WHERE MenuId = @MenuId AND RoleId NOT IN (1, 7);

            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 1)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId = 1 AND MenuId = @MenuId)
                INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (1, @MenuId);

            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 7)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId = 7 AND MenuId = @MenuId)
                INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (7, @MenuId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep menu configuration and role assignments when rolling back application code.
    }
}
