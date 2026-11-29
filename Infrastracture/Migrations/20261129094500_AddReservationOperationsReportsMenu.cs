using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <summary>
    /// افزودن داشبورد مدیریتی، گزارش چاپ ژتون و کیفیت داده به منوی گزارشات.
    /// </summary>
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261129094500_AddReservationOperationsReportsMenu")]
    public sealed class AddReservationOperationsReportsMenu : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @ParentId bigint;

                SELECT TOP (1) @ParentId = [Id]
                FROM [dbo].[Menus]
                WHERE [ParentId] IS NULL AND [Title] = N'گزارشات'
                  AND ISNULL([IsDeleted], 0) = 0
                ORDER BY [Id];

                IF @ParentId IS NULL
                BEGIN
                    INSERT INTO [dbo].[Menus]
                        ([Title], [Sort], [MaterialIcon], [HasLink], [ShowInMenu],
                         [IsEnabled], [IsDeleted], [NeedReAuthorize], [CreateDate])
                    VALUES
                        (N'گزارشات',
                         ISNULL((SELECT MAX([Sort]) FROM [dbo].[Menus] WHERE [ParentId] IS NULL), 0) + 1,
                         N'assessment', 0, 1, 1, 0, 0, SYSDATETIME());
                    SET @ParentId = CONVERT(bigint, SCOPE_IDENTITY());
                END;

                DECLARE @Reports TABLE
                (
                    [Title] nvarchar(200) NOT NULL,
                    [Action] nvarchar(100) NOT NULL,
                    [Sort] int NOT NULL
                );

                INSERT INTO @Reports ([Title], [Action], [Sort])
                VALUES
                    (N'داشبورد مدیریتی رزرو و چاپ', N'Dashboard', 7),
                    (N'گزارش ژتون و چاپ', N'Prints', 8),
                    (N'گزارش کیفیت اطلاعات', N'Quality', 9),
                    (N'خلاصه خطاهای سامانه', N'Errors', 10);

                INSERT INTO [dbo].[Menus]
                    ([Title], [ParentId], [Area], [Controller], [Action], [Sort],
                     [HasLink], [ShowInMenu], [IsEnabled], [IsDeleted],
                     [NeedReAuthorize], [CreateDate])
                SELECT r.[Title], @ParentId, N'FoodPlan', N'OperationalReports', r.[Action], r.[Sort],
                       1, 1, 1, 0, 0, SYSDATETIME()
                FROM @Reports r
                WHERE NOT EXISTS
                (
                    SELECT 1 FROM [dbo].[Menus] m
                    WHERE LOWER(ISNULL(m.[Area], N'')) = N'foodplan'
                      AND LOWER(ISNULL(m.[Controller], N'')) = N'operationalreports'
                      AND LOWER(ISNULL(m.[Action], N'')) = LOWER(r.[Action])
                      AND ISNULL(m.[IsDeleted], 0) = 0
                );

                IF EXISTS (SELECT 1 FROM [dbo].[Roles] WHERE [Id] = 1)
                BEGIN
                    INSERT INTO [dbo].[RoleMenus] ([RoleId], [MenuId])
                    SELECT 1, m.[Id]
                    FROM [dbo].[Menus] m
                    WHERE (m.[Id] = @ParentId OR
                           (LOWER(ISNULL(m.[Area], N'')) = N'foodplan' AND
                            LOWER(ISNULL(m.[Controller], N'')) = N'operationalreports' AND
                            LOWER(ISNULL(m.[Action], N'')) IN (N'dashboard', N'prints', N'quality', N'errors')))
                      AND NOT EXISTS
                      (
                          SELECT 1 FROM [dbo].[RoleMenus] rm
                          WHERE rm.[RoleId] = 1 AND rm.[MenuId] = m.[Id]
                      );
                END;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // حفاظ بر دسترسی‌های منو پس از واگذاری به نقش‌های دیگر، حذف خودکار انجام نمی‌شود.
        }
    }
}
