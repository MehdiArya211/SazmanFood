using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261213130000_RegisterSettingsSidebarMenus")]
public sealed class RegisterSettingsSidebarMenus : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @ParentId bigint;
            SELECT TOP (1) @ParentId = Id
            FROM dbo.Menus
            WHERE ParentId IS NULL
              AND Title = N'امکانات مدیریتی'
              AND ISNULL(IsDeleted, 0) = 0
            ORDER BY Id;

            IF @ParentId IS NOT NULL
            BEGIN
                DECLARE @Items TABLE
                (
                    SortOrder int NOT NULL,
                    Title nvarchar(200) NOT NULL,
                    MaterialIcon nvarchar(100) NOT NULL,
                    Controller nvarchar(100) NOT NULL,
                    Action nvarchar(100) NOT NULL,
                    Parameters nvarchar(1000) NULL,
                    Description nvarchar(300) NOT NULL
                );

                INSERT INTO @Items
                    (SortOrder, Title, MaterialIcon, Controller, Action, Parameters, Description)
                VALUES
                    (1, N'مرکز تنظیمات سامانه', N'tune', N'QuotaControl', N'Index', NULL,
                     N'مرکز مدیریت تنظیمات سامانه'),
                    (2, N'تنظیمات عمومی و امنیت', N'admin_panel_settings', N'QuotaControl', N'Index', N'{"fragment":"general-system-settings"}',
                     N'تنظیمات عمومی و امنیت حساب'),
                    (3, N'آماده‌سازی ورود اولیه پرسنل', N'manage_accounts', N'QuotaControl', N'Index', N'{"fragment":"initial-personnel-login"}',
                     N'آماده‌سازی حساب ورود اولیه پرسنل'),
                    (4, N'رزرو، ورود چهره و چاپ ژتون', N'schedule', N'QuotaControl', N'Index', N'{"fragment":"food-timing-settings"}',
                     N'تنظیمات رزرو غذا، ورود با چهره و چاپ ژتون'),
                    (5, N'تنظیمات پشتیبانی', N'support_agent', N'QuotaControl', N'Index', N'{"fragment":"support-chat-settings"}',
                     N'تنظیمات پشتیبانی و گفتگوی آنلاین'),
                    (6, N'عیب‌یابی چاپگر سرور', N'print', N'QuotaControl', N'PrinterDiagnostics', NULL,
                     N'بررسی وضعیت چاپگر متصل به سرور'),
                    (7, N'ورود به جای کاربر', N'supervisor_account', N'UserImpersonation', N'Index', NULL,
                     N'ورود موقت مدیر به حساب کاربر'),
                    (8, N'آیکون‌های غذا و تغذیه', N'restaurant_menu', N'FoodIcons', N'Index', NULL,
                     N'مدیریت آیکون‌های غذا و تغذیه');

                DECLARE @SortOrder int, @Title nvarchar(200), @MaterialIcon nvarchar(100),
                        @Controller nvarchar(100), @Action nvarchar(100),
                        @Parameters nvarchar(1000), @Description nvarchar(300),
                        @MenuId bigint, @Sort int;
                DECLARE menu_cursor CURSOR LOCAL FAST_FORWARD FOR
                    SELECT SortOrder, Title, MaterialIcon, Controller, Action, Parameters, Description
                    FROM @Items ORDER BY SortOrder;

                OPEN menu_cursor;
                FETCH NEXT FROM menu_cursor INTO
                    @SortOrder, @Title, @MaterialIcon, @Controller, @Action, @Parameters, @Description;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SET @MenuId = NULL;
                    SELECT TOP (1) @MenuId = Id
                    FROM dbo.Menus
                    WHERE ParentId = @ParentId AND Title = @Title AND ISNULL(IsDeleted, 0) = 0
                    ORDER BY Id;

                    SELECT @Sort = ISNULL(MAX(Sort), 0) + 1
                    FROM dbo.Menus WHERE ParentId = @ParentId;

                    IF @MenuId IS NULL
                    BEGIN
                        INSERT INTO dbo.Menus
                            (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                             NeedReAuthorize, Area, Controller, Action, Parameters, Description,
                             RegUserId, LastEditUserId, RegDate, LastEditDate, CreateDate, IsDeleted)
                        VALUES
                            (@Title, @ParentId, @Sort, @MaterialIcon, 1, 1, 1, 0,
                             N'Admin', @Controller, @Action, @Parameters, @Description,
                             NULL, NULL, NULL, NULL, SYSDATETIME(), 0);
                        SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
                    END
                    ELSE
                    BEGIN
                        UPDATE dbo.Menus
                    SET Sort = @Sort, MaterialIcon = @MaterialIcon,
                            ShowInMenu = 1, IsEnabled = 1, HasLink = 1, NeedReAuthorize = 0,
                            Area = N'Admin', Controller = @Controller, Action = @Action,
                            Parameters = @Parameters, Description = @Description, IsDeleted = 0
                        WHERE Id = @MenuId;
                    END;

                    IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id = 1)
                       AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId = 1 AND MenuId = @MenuId)
                        INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (1, @MenuId);

                    FETCH NEXT FROM menu_cursor INTO
                        @SortOrder, @Title, @MaterialIcon, @Controller, @Action, @Parameters, @Description;
                END;
                CLOSE menu_cursor;
                DEALLOCATE menu_cursor;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep menu rows and role assignments when rolling back application code.
    }
}
