using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261209180000_GuestFoodWorkflowPermissions")]
public sealed class GuestFoodWorkflowPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @ViewId bigint;
            SELECT TOP (1) @ViewId = Id FROM dbo.Menus
            WHERE LOWER(Area) = N'foodplan' AND LOWER(Controller) = N'guestextrafoodrequest'
              AND LOWER(Action) = N'index' AND ISNULL(IsDeleted, 0) = 0 ORDER BY Id;

            IF @ViewId IS NULL
            BEGIN
                INSERT INTO dbo.Menus
                    (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                     NeedReAuthorize, Area, Controller, Action, Description, CreateDate, IsDeleted)
                VALUES (N'تعیین بن مازاد و مهمان', NULL,
                    ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL), 0) + 1,
                    N'assignment', 1, 1, 1, 0, N'FoodPlan', N'GuestExtraFoodRequest', N'Index',
                    N'مشاهدهٔ درخواست‌های بن مازاد و مهمان', SYSDATETIME(), 0);
                SET @ViewId = CONVERT(bigint, SCOPE_IDENTITY());
            END;

            UPDATE dbo.Menus SET IsEnabled = 1, ShowInMenu = 1
            WHERE Id = @ViewId;

            DECLARE @Actions TABLE (ActionName nvarchar(30), Title nvarchar(100));
            INSERT INTO @Actions VALUES
                (N'Create', N'ثبت و ویرایش درخواست'), (N'Send', N'ارسال برای تأیید'),
                (N'Approve', N'تأیید درخواست'), (N'Return', N'عودت برای اصلاح'),
                (N'Cancel', N'لغو درخواست');

            DECLARE @Action nvarchar(30), @Title nvarchar(100), @MenuId bigint;
            DECLARE action_cursor CURSOR LOCAL FAST_FORWARD FOR
                SELECT ActionName, Title FROM @Actions;
            OPEN action_cursor;
            FETCH NEXT FROM action_cursor INTO @Action, @Title;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                SET @MenuId = NULL;
                SELECT TOP (1) @MenuId = Id FROM dbo.Menus
                WHERE LOWER(Area) = N'foodplan' AND LOWER(Controller) = N'guestextrafoodrequest'
                    AND LOWER(Action) = LOWER(@Action) AND ISNULL(IsDeleted, 0) = 0 ORDER BY Id;
                IF @MenuId IS NULL
                BEGIN
                    INSERT INTO dbo.Menus
                        (Title, ParentId, Sort, MaterialIcon, ShowInMenu, IsEnabled, HasLink,
                         NeedReAuthorize, Area, Controller, Action, Description, CreateDate, IsDeleted)
                    VALUES (@Title, @ViewId, 10, NULL, 0, 1, 0, 0,
                        N'FoodPlan', N'GuestExtraFoodRequest', @Action,
                        N'مجوز عملیات درخواست بن مازاد و مهمان', SYSDATETIME(), 0);
                    SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
                END;

                INSERT INTO dbo.RoleMenus (RoleId, MenuId)
                SELECT r.Id, @MenuId FROM dbo.Roles r
                WHERE (r.Id = 1 OR
                    (@Action IN (N'Create', N'Send') AND r.Id IN (3, 4, 6)) OR
                    (@Action IN (N'Approve', N'Return') AND r.Id IN (5, 6)) OR
                    (@Action = N'Cancel' AND r.Id = 6))
                    AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus rm
                    WHERE rm.RoleId = r.Id AND rm.MenuId = @MenuId);

                FETCH NEXT FROM action_cursor INTO @Action, @Title;
            END;
            CLOSE action_cursor;
            DEALLOCATE action_cursor;

            INSERT INTO dbo.RoleMenus (RoleId, MenuId)
            SELECT r.Id, @ViewId FROM dbo.Roles r
            WHERE r.Id IN (1, 3, 4, 5, 6)
                AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus rm
                    WHERE rm.RoleId = r.Id AND rm.MenuId = @ViewId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Existing administrators may have edited these grants; preserve them on rollback.
    }
}
