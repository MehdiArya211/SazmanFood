using Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Infrastracture.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261210130000_AddSupportChat")]
public sealed class AddSupportChat : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.SupportChatSettings (
                Id int NOT NULL CONSTRAINT PK_SupportChatSettings PRIMARY KEY,
                Enabled bit NOT NULL CONSTRAINT DF_SupportChatEnabled DEFAULT 1,
                AttachmentsEnabled bit NOT NULL CONSTRAINT DF_SupportChatAttachments DEFAULT 1);
            INSERT INTO dbo.SupportChatSettings (Id, Enabled, AttachmentsEnabled) VALUES (1, 1, 1);
            CREATE TABLE dbo.SupportConversations (
                Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupportConversations PRIMARY KEY,
                UserId bigint NOT NULL,
                CreatedUtc datetime2 NOT NULL,
                UpdatedUtc datetime2 NOT NULL,
                CONSTRAINT FK_SupportConversations_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id));
            CREATE UNIQUE INDEX IX_SupportConversations_UserId ON dbo.SupportConversations(UserId);
            CREATE INDEX IX_SupportConversations_UpdatedUtc ON dbo.SupportConversations(UpdatedUtc DESC);
            CREATE TABLE dbo.SupportMessages (
                Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupportMessages PRIMARY KEY,
                ConversationId bigint NOT NULL,
                SenderId bigint NOT NULL,
                Body nvarchar(4000) NULL,
                CreatedUtc datetime2 NOT NULL,
                ReadUtc datetime2 NULL,
                AttachmentName nvarchar(255) NULL,
                StorageName char(32) NULL,
                ContentType nvarchar(100) NULL,
                ByteLength bigint NULL,
                CONSTRAINT FK_SupportMessages_Conversation FOREIGN KEY (ConversationId) REFERENCES dbo.SupportConversations(Id),
                CONSTRAINT FK_SupportMessages_Sender FOREIGN KEY (SenderId) REFERENCES dbo.Users(Id));
            CREATE INDEX IX_SupportMessages_Conversation_Id ON dbo.SupportMessages(ConversationId, Id);
            CREATE INDEX IX_SupportMessages_Attachment ON dbo.SupportMessages(Id) WHERE StorageName IS NOT NULL;

            DECLARE @MenuId bigint;
            SELECT TOP (1) @MenuId=Id FROM dbo.Menus
             WHERE LOWER(Area)=N'admin' AND LOWER(Controller)=N'supportchat' AND LOWER(Action)=N'index' AND IsDeleted=0;
            IF @MenuId IS NULL BEGIN
                INSERT dbo.Menus (Title,ParentId,Sort,MaterialIcon,ShowInMenu,IsEnabled,HasLink,NeedReAuthorize,
                    Area,Controller,Action,Parameters,Description,RegUserId,LastEditUserId,RegDate,LastEditDate,CreateDate,IsDeleted)
                VALUES (N'گفتگوی آنلاین با پشتیبان',NULL,
                    ISNULL((SELECT MAX(Sort) FROM dbo.Menus WHERE ParentId IS NULL),0)+1,
                    N'support_agent',1,1,1,0,N'Admin',N'SupportChat',N'Index',NULL,
                    N'گفتگوی پشتیبانی؛ دسترسی سایر نقش‌ها از مدیریت نقش‌ها قابل تنظیم است',
                    NULL,NULL,NULL,NULL,SYSDATETIME(),0);
                SET @MenuId=SCOPE_IDENTITY();
            END;
            INSERT dbo.RoleMenus(RoleId,MenuId)
            SELECT r.Id,@MenuId FROM dbo.Roles r WHERE r.Id IN (1,7)
              AND NOT EXISTS (SELECT 1 FROM dbo.RoleMenus rm WHERE rm.RoleId=r.Id AND rm.MenuId=@MenuId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM dbo.RoleMenus WHERE MenuId IN
                (SELECT Id FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'SupportChat' AND Action=N'Index');
            DELETE FROM dbo.Menus WHERE Area=N'Admin' AND Controller=N'SupportChat' AND Action=N'Index';
            DROP TABLE dbo.SupportMessages;
            DROP TABLE dbo.SupportConversations;
            DROP TABLE dbo.SupportChatSettings;
            """);
    }
}
