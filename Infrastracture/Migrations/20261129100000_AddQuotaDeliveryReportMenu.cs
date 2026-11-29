using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <summary>
    /// افزودن گزارش تحویل ثبت‌شدهٔ ژتون‌های سهمیه‌ای به منوی گزارشات.
    /// </summary>
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261129100000_AddQuotaDeliveryReportMenu")]
    public sealed class AddQuotaDeliveryReportMenu : Migration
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

                DECLARE @MenuId bigint;

                SELECT TOP (1) @MenuId = [Id]
                FROM [dbo].[Menus]
                WHERE LOWER(ISNULL([Area], N'')) = N'foodplan'
                  AND LOWER(ISNULL([Controller], N'')) = N'operationalreports'
                  AND LOWER(ISNULL([Action], N'')) = N'deliveries'
                  AND ISNULL([IsDeleted], 0) = 0;

                IF @MenuId IS NULL
                BEGIN
                    INSERT INTO [dbo].[Menus]
                        ([Title], [ParentId], [Area], [Controller], [Action], [Sort],
                         [HasLink], [ShowInMenu], [IsEnabled], [IsDeleted],
                         [NeedReAuthorize], [CreateDate])
                    VALUES
                        (N'گزارش تحویل ژتون‌های سهمیه‌ای', @ParentId, N'FoodPlan',
                         N'OperationalReports', N'Deliveries', 11,
                         1, 1, 1, 0, 0, SYSDATETIME());
                    SET @MenuId = CONVERT(bigint, SCOPE_IDENTITY());
                END;

                IF EXISTS (SELECT 1 FROM [dbo].[Roles] WHERE [Id] = 1)
                   AND NOT EXISTS
                       (SELECT 1 FROM [dbo].[RoleMenus] WHERE [RoleId] = 1 AND [MenuId] = @MenuId)
                BEGIN
                    INSERT INTO [dbo].[RoleMenus] ([RoleId], [MenuId]) VALUES (1, @MenuId);
                END;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // دسترسی ثبت‌شدهٔ مدیران نگه داشته می‌شود.
        }
    }
}
