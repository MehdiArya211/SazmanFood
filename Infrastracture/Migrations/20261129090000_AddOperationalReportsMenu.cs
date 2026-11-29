using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <summary>
    /// پیوند دادن گزارش ورود، فعالیت کاربران و خطاهای سامانه به منوی گزارشات.
    /// </summary>
    [DbContext(typeof(ApplicationContext))]
    [Migration("20261129090000_AddOperationalReportsMenu")]
    public sealed class AddOperationalReportsMenu : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @ParentId bigint;

                SELECT TOP (1) @ParentId = [Id]
                FROM [dbo].[Menus]
                WHERE [ParentId] IS NULL
                  AND [Title] = N'گزارشات'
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
                    [Area] nvarchar(100) NOT NULL,
                    [Controller] nvarchar(100) NOT NULL,
                    [Action] nvarchar(100) NOT NULL,
                    [Sort] int NOT NULL
                );

                INSERT INTO @Reports ([Title], [Area], [Controller], [Action], [Sort])
                VALUES
                    (N'گزارش ورود و خروج کاربران', N'LogSystem', N'LoginLogs', N'index', 4),
                    (N'گزارش فعالیت کاربران', N'LogSystem', N'ActionLogs', N'index', 5),
                    (N'گزارش خطاهای سامانه', N'LogSystem', N'SeriLog', N'Diagnostics', 6);

                INSERT INTO [dbo].[Menus]
                    ([Title], [ParentId], [Area], [Controller], [Action], [Sort],
                     [HasLink], [ShowInMenu], [IsEnabled], [IsDeleted],
                     [NeedReAuthorize], [CreateDate])
                SELECT r.[Title], @ParentId, r.[Area], r.[Controller], r.[Action], r.[Sort],
                       1, 1, 1, 0, 0, SYSDATETIME()
                FROM @Reports r
                WHERE NOT EXISTS
                (
                    SELECT 1
                    FROM [dbo].[Menus] m
                    WHERE LOWER(ISNULL(m.[Area], N'')) = LOWER(r.[Area])
                      AND LOWER(ISNULL(m.[Controller], N'')) = LOWER(r.[Controller])
                      AND LOWER(ISNULL(m.[Action], N'')) = LOWER(r.[Action])
                      AND ISNULL(m.[IsDeleted], 0) = 0
                );

                IF EXISTS (SELECT 1 FROM [dbo].[Roles] WHERE [Id] = 1)
                BEGIN
                    INSERT INTO [dbo].[RoleMenus] ([RoleId], [MenuId])
                    SELECT 1, m.[Id]
                    FROM [dbo].[Menus] m
                    WHERE (m.[Id] = @ParentId OR
                           (LOWER(ISNULL(m.[Area], N'')) = N'logsystem' AND
                            ((LOWER(ISNULL(m.[Controller], N'')) = N'loginlogs' AND LOWER(ISNULL(m.[Action], N'')) = N'index') OR
                             (LOWER(ISNULL(m.[Controller], N'')) = N'actionlogs' AND LOWER(ISNULL(m.[Action], N'')) = N'index') OR
                             (LOWER(ISNULL(m.[Controller], N'')) = N'serilog' AND LOWER(ISNULL(m.[Action], N'')) = N'diagnostics'))))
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
            // منوها ممکن است در تنظیمات نقش‌ها استفاده شده باشند؛ در Down دسترسی‌های موجود حذف نمی‌شوند.
        }
    }
}
