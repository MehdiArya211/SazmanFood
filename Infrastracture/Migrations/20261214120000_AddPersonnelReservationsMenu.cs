using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261214120000_AddPersonnelReservationsMenu")]
public sealed class AddPersonnelReservationsMenu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @MenuId bigint;
            SELECT TOP(1) @MenuId=Id FROM dbo.Menus
            WHERE LOWER(Area)=N'admin' AND LOWER(Controller)=N'personnelreservations'
              AND LOWER(Action)=N'index' AND IsDeleted=0 ORDER BY Id;
            IF @MenuId IS NULL
            BEGIN
                INSERT dbo.Menus
                    (Title,ParentId,Sort,MaterialIcon,ShowInMenu,IsEnabled,HasLink,NeedReAuthorize,
                     Area,Controller,Action,Parameters,Description,
                     RegUserId,LastEditUserId,RegDate,LastEditDate,CreateDate,IsDeleted)
                VALUES
                    (N'رزرو غذا برای پرسنل',NULL,
                     ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL),0)+1,
                     N'person_add',1,1,1,0,N'admin',N'personnelreservations',N'index',NULL,
                     N'جست‌وجوی فرد و ثبت رزرو روز و وعده به نام او با حفظ محدودیت‌های رزرو',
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
        // Preserve configured menus and role grants on rollback.
    }
}
