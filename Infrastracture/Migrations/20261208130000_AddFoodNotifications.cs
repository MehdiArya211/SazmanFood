using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261208130000_AddFoodNotifications")]
public sealed class AddFoodNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.FoodNotifications
            (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_FoodNotifications PRIMARY KEY,
                Title nvarchar(200) NOT NULL,
                Body nvarchar(max) NOT NULL,
                CreatedBy bigint NOT NULL,
                CreatedAtUtc datetime2 NOT NULL CONSTRAINT DF_FoodNotifications_CreatedAtUtc DEFAULT SYSUTCDATETIME(),
                IsActive bit NOT NULL CONSTRAINT DF_FoodNotifications_IsActive DEFAULT 1,
                ImageOriginalName nvarchar(200) NULL,
                ImageStoredName nvarchar(30) NULL,
                ImageSize bigint NULL,
                AttachmentOriginalName nvarchar(200) NULL,
                AttachmentStoredName nvarchar(40) NULL,
                AttachmentSize bigint NULL
            );

            CREATE INDEX IX_FoodNotifications_IsActive_CreatedAtUtc
                ON dbo.FoodNotifications (IsActive, CreatedAtUtc DESC);

            CREATE TABLE dbo.FoodNotificationReads
            (
                NotificationId uniqueidentifier NOT NULL,
                UserId bigint NOT NULL,
                ReadAtUtc datetime2 NOT NULL CONSTRAINT DF_FoodNotificationReads_ReadAtUtc DEFAULT SYSUTCDATETIME(),
                CONSTRAINT PK_FoodNotificationReads PRIMARY KEY (NotificationId, UserId),
                CONSTRAINT FK_FoodNotificationReads_FoodNotifications FOREIGN KEY (NotificationId)
                    REFERENCES dbo.FoodNotifications(Id) ON DELETE CASCADE
            );

            CREATE INDEX IX_FoodNotificationReads_UserId_ReadAtUtc
                ON dbo.FoodNotificationReads (UserId, ReadAtUtc);

            DECLARE @InboxId bigint, @ManageId bigint;

            SELECT TOP (1) @InboxId = Id
            FROM dbo.Menus
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'admin'
              AND LOWER(LTRIM(RTRIM(ISNULL(Controller, N'')))) = N'notifications'
              AND LOWER(LTRIM(RTRIM(ISNULL(Action, N'')))) = N'index'
              AND IsDeleted = 0
            ORDER BY Id;

            IF @InboxId IS NULL
            BEGIN
                INSERT INTO dbo.Menus
                    (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                     NeedReAuthorize, Area, Controller, Action, Parameters, Description,
                     RegUserId, LastEditUserId, RegDate, LastEditDate, CreateDate, IsDeleted)
                VALUES
                    (N'اعلان‌های من', NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL), 0) + 1,
                     N'notifications', 1, 1, 1, 0, N'Admin', N'Notifications', N'Index', NULL,
                     N'مشاهدهٔ اعلان‌های سامانه و پیوست‌های آن',
                     NULL, NULL, NULL, NULL, SYSDATETIME(), 0);
                SET @InboxId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            UPDATE dbo.Menus SET Title=N'اعلان‌های من', MaterialIcon=N'notifications',
                ShowInMenu=1, IsEnabled=1, HasLink=1, IsDeleted=0 WHERE Id=@InboxId;

            -- صندوق اعلان برای همهٔ نقش‌های فعال
            INSERT INTO dbo.RoleMenus (RoleId, MenuId)
            SELECT r.Id, @InboxId
            FROM dbo.Roles r
            WHERE r.IsEnabled=1 AND ISNULL(r.IsDeleted,0)=0
              AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus rm WHERE rm.RoleId=r.Id AND rm.MenuId=@InboxId);

            SELECT TOP (1) @ManageId = Id
            FROM dbo.Menus
            WHERE LOWER(LTRIM(RTRIM(ISNULL(Area, N'')))) = N'admin'
              AND LOWER(LTRIM(RTRIM(ISNULL(Controller, N'')))) = N'notifications'
              AND LOWER(LTRIM(RTRIM(ISNULL(Action, N'')))) = N'manage'
              AND IsDeleted = 0
            ORDER BY Id;

            IF @ManageId IS NULL
            BEGIN
                INSERT INTO dbo.Menus
                    (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                     NeedReAuthorize, Area, Controller, Action, Parameters, Description,
                     RegUserId, LastEditUserId, RegDate, LastEditDate, CreateDate, IsDeleted)
                VALUES
                    (N'مدیریت اعلان‌ها', NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL), 0) + 1,
                     N'campaign', 1, 1, 1, 0, N'Admin', N'Notifications', N'Manage', NULL,
                     N'ثبت، پیوست و مدیریت اعلان‌های همهٔ کاربران',
                     NULL, NULL, NULL, NULL, SYSDATETIME(), 0);
                SET @ManageId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            UPDATE dbo.Menus SET Title=N'مدیریت اعلان‌ها', MaterialIcon=N'campaign',
                ShowInMenu=1, IsEnabled=1, HasLink=1, IsDeleted=0 WHERE Id=@ManageId;

            -- منوی مدیریت فقط به نقش مدیر سامانه داده شود.
            DELETE FROM dbo.RoleMenus WHERE MenuId=@ManageId AND RoleId<>1;
            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id=1 AND IsEnabled=1 AND ISNULL(IsDeleted,0)=0)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId=1 AND MenuId=@ManageId)
                INSERT INTO dbo.RoleMenus (RoleId, MenuId) VALUES (1, @ManageId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;
            SELECT @MenuId=Id FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'Notifications' AND Action=N'Index';
            IF @MenuId IS NOT NULL DELETE FROM dbo.RoleMenus WHERE MenuId=@MenuId;
            DELETE FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'Notifications' AND Action=N'Index';
            SELECT @MenuId=Id FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'Notifications' AND Action=N'Manage';
            IF @MenuId IS NOT NULL DELETE FROM dbo.RoleMenus WHERE MenuId=@MenuId;
            DELETE FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'Notifications' AND Action=N'Manage';
            DROP TABLE dbo.FoodNotificationReads;
            DROP TABLE dbo.FoodNotifications;
            """);
    }
}
