using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261214070000_AddSupportManagerPermission")]
public sealed class AddSupportManagerPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;
            SELECT TOP (1) @MenuId=Id FROM dbo.Menus
            WHERE LOWER(Area)=N'admin' AND LOWER(Controller)=N'supportchat'
              AND LOWER(Action)=N'manage' AND IsDeleted=0 ORDER BY Id;
            IF @MenuId IS NULL
            BEGIN
                INSERT dbo.Menus
                    (Title,ParentId,Sort,MaterialIcon,ShowInMenu,IsEnabled,HasLink,NeedReAuthorize,
                     Area,Controller,Action,Parameters,Description,
                     RegUserId,LastEditUserId,RegDate,LastEditDate,CreateDate,IsDeleted)
                VALUES
                    (N'مدیریت پشتیبانی آنلاین',NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL),0)+1,
                     N'headset_mic',1,1,1,0,N'Admin',N'SupportChat',N'Manage',NULL,
                     N'مشاهده همه گفتگوها، پاسخگویی، مدیریت پیوست‌ها و تنظیمات پشتیبانی آنلاین',
                     NULL,NULL,NULL,NULL,SYSDATETIME(),0);
                SET @MenuId=CONVERT(bigint,SCOPE_IDENTITY());
            END;
            IF EXISTS (SELECT 1 FROM dbo.Roles WHERE Id=1)
               AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus WHERE RoleId=1 AND MenuId=@MenuId)
                INSERT dbo.RoleMenus(RoleId,MenuId) VALUES(1,@MenuId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve configured role permissions on rollback.
    }
}
