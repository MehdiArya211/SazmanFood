using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261213100000_GuestRequestSingleRecipient")]
public sealed class GuestRequestSingleRecipient : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "RecipientUserId",
            table: "GuestExtraFoodRequests",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RecipientFullName",
            table: "GuestExtraFoodRequests",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        // درخواست‌های در حال بررسی قدیمی را به یک تأییدکنندهٔ واجد شرایط اختصاص بده
        // تا پس از ارتقا نیز گیرندهٔ یکتای مشخص و قابل پیگیری داشته باشند.
        migrationBuilder.Sql("""
            UPDATE req
            SET RecipientUserId = recipient.Id,
                RecipientFullName = recipient.Name
            FROM dbo.GuestExtraFoodRequests AS req
            OUTER APPLY
            (
                SELECT TOP (1) userRow.Id, userRow.Name
                FROM dbo.Users AS userRow
                WHERE userRow.IsEnabled = 1
                  AND ISNULL(userRow.IsDeleted, 0) = 0
                  AND EXISTS
                  (
                      SELECT 1
                      FROM dbo.Roles AS roleRow
                      WHERE roleRow.Id = userRow.RoleId
                        AND roleRow.IsEnabled = 1
                        AND ISNULL(roleRow.IsDeleted, 0) = 0
                  )
                  AND userRow.OmdOrgId = req.OrgId
                  AND
                  (
                      userRow.RoleId = 1
                      OR
                      (
                          EXISTS
                          (
                              SELECT 1
                              FROM dbo.RoleMenus AS roleMenu
                              INNER JOIN dbo.Menus AS menu ON menu.Id = roleMenu.MenuId
                              WHERE roleMenu.RoleId = userRow.RoleId
                                AND menu.Area = N'FoodPlan'
                                AND menu.Controller = N'GuestExtraFoodRequest'
                                AND menu.Action = N'Approve'
                                AND menu.IsEnabled = 1
                                AND ISNULL(menu.IsDeleted, 0) = 0
                          )
                          AND EXISTS
                          (
                              SELECT 1
                              FROM dbo.RoleMenus AS roleMenu
                              INNER JOIN dbo.Menus AS menu ON menu.Id = roleMenu.MenuId
                              WHERE roleMenu.RoleId = userRow.RoleId
                                AND menu.Area = N'FoodPlan'
                                AND menu.Controller = N'GuestExtraFoodRequest'
                                AND menu.Action = N'Index'
                                AND menu.IsEnabled = 1
                                AND ISNULL(menu.IsDeleted, 0) = 0
                          )
                      )
                  )
                ORDER BY CASE WHEN userRow.RoleId = 1 THEN 1 ELSE 0 END,
                         userRow.Id
            ) AS recipient
            WHERE req.Status = 2
              AND req.RecipientUserId IS NULL
              AND recipient.Id IS NOT NULL;

            UPDATE dbo.GuestExtraFoodRequests
            SET RecipientUserId = ApproverId,
                RecipientFullName = ApproverFullName
            WHERE Status = 3
              AND RecipientUserId IS NULL
              AND ApproverId IS NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RecipientFullName",
            table: "GuestExtraFoodRequests");

        migrationBuilder.DropColumn(
            name: "RecipientUserId",
            table: "GuestExtraFoodRequests");
    }
}
