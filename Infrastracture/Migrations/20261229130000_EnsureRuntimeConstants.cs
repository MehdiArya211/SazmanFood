using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    public partial class EnsureRuntimeConstants : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Type is the logical key; SQL Server allocates the identity Id.
            // Include type 11 for databases where the original mig_x1 was already applied.
            migrationBuilder.Sql("""
                INSERT INTO [dbo].[Constants] ([CreateDate], [IsDeleted], [Title], [Type], [Value])
                SELECT SYSUTCDATETIME(), 0, seed.[Title], seed.[Type], NULL
                FROM (VALUES
                    (11, N'خروج خودکار پس از بی‌فعالیتی'),
                    (12, N'پیام ژتون دریافت‌شده در ورود با چهره'),
                    (13, N'آدرس پایه API نرم‌افزار تخلیه (مدیریت یکپارچه دستگاه‌ها)'),
                    (14, N'نام کاربری API نرم‌افزار تخلیه'),
                    (15, N'رمز عبور API نرم‌افزار تخلیه'),
                    (16, N'پیام نبود رزرو وعده جاری در ورود با چهره')
                ) AS seed([Type], [Title])
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM [dbo].[Constants] AS existing WITH (UPDLOCK, HOLDLOCK)
                    WHERE existing.[Type] = seed.[Type]
                      AND (existing.[IsDeleted] = 0 OR existing.[IsDeleted] IS NULL)
                );
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Do not delete settings: this migration may have reused existing rows,
            // and newly inserted rows may have since received administrator values.
        }
    }
}
