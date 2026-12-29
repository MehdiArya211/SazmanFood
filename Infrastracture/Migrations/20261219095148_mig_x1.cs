using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations
{
    /// <inheritdoc />
    public partial class mig_x1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO [dbo].[Constants] ([CreateDate], [IsDeleted], [Title], [Type], [Value])
                SELECT SYSUTCDATETIME(), 0, seed.[Title], seed.[Type], NULL
                FROM (VALUES
                    (11, N'خروج خودکار پس از بی‌فعالیتی')
                ) AS seed([Type], [Title])
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM [dbo].[Constants] AS existing WITH (UPDLOCK, HOLDLOCK)
                    WHERE existing.[Type] = seed.[Type]
                      AND (existing.[IsDeleted] = 0 OR existing.[IsDeleted] IS NULL)
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve operational settings, including rows that existed before this migration.
        }
    }
}
