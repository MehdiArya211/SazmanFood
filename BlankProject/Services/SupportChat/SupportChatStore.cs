using Microsoft.Data.SqlClient;
using System.Data;

namespace Food.Services.SupportChat;

public sealed record SupportMessage(long Id, long ConversationId, long SenderId, string? Body,
    DateTime CreatedUtc, DateTime? ReadUtc, string? AttachmentName, long? ByteLength);
public sealed record SupportThread(long Id, long UserId, string Name, string Username,
    DateTime UpdatedUtc, int Unread, string? LastMessage);
public sealed record SupportAttachment(long MessageId, long ConversationId, long UserId, long SenderId, string Name,
    string Username, string FileName, string StorageName, string ContentType, long Size, DateTime CreatedUtc);

public sealed class SupportChatStore(IConfiguration configuration, IWebHostEnvironment environment)
{
    private readonly string _connection = configuration.GetConnectionString("ApplicationContext")
        ?? throw new InvalidOperationException("ApplicationContext is missing");
    private readonly string _root = ResolveRoot(configuration, environment);

    private static string ResolveRoot(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var root = Path.GetFullPath(configuration["SupportChat:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "SupportChat"));
        var web = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (root == web || root.StartsWith(web + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Support chat files must be outside wwwroot");
        return root;
    }

    private static SqlParameter P(string name, object? value) => new(name, value ?? DBNull.Value);
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var connection = new SqlConnection(_connection);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task<(bool Enabled, bool Attachments)> Settings(CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("SELECT Enabled,AttachmentsEnabled FROM dbo.SupportChatSettings WHERE Id=1", db);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetBoolean(0), reader.GetBoolean(1)) : (false, false);
    }

    public async Task SaveSettings(bool enabled, bool attachments, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("UPDATE dbo.SupportChatSettings SET Enabled=@enabled,AttachmentsEnabled=@attachments WHERE Id=1", db);
        cmd.Parameters.AddRange([P("@enabled", enabled), P("@attachments", attachments)]);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> RoleAllowed(long roleId, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.RoleMenus rm JOIN dbo.Menus m ON m.Id=rm.MenuId
                WHERE rm.RoleId=@role AND LOWER(m.Area)=N'admin' AND LOWER(m.Controller)=N'supportchat' AND LOWER(m.Action) IN (N'index',N'manage')
                  AND m.IsEnabled=1 AND m.IsDeleted=0) THEN 1 ELSE 0 END
            """, db);
        cmd.Parameters.Add(P("@role", roleId));
        return (int)(await cmd.ExecuteScalarAsync(ct) ?? 0) == 1;
    }

    public async Task<bool> CanManage(long roleId, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.RoleMenus rm JOIN dbo.Menus m ON m.Id=rm.MenuId
                WHERE rm.RoleId=@role AND LOWER(m.Area)=N'admin'
                  AND LOWER(m.Controller)=N'supportchat' AND LOWER(m.Action)=N'manage'
                  AND m.IsEnabled=1 AND m.IsDeleted=0 AND m.HasLink=1
            ) THEN 1 ELSE 0 END
            """, db);
        cmd.Parameters.Add(P("@role", roleId));
        return (int)(await cmd.ExecuteScalarAsync(ct) ?? 0) == 1;
    }

    public async Task<long> Conversation(long userId, bool create, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand(create ? """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            IF NOT EXISTS (SELECT 1 FROM dbo.SupportConversations WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@user)
                INSERT dbo.SupportConversations(UserId,CreatedUtc,UpdatedUtc) VALUES(@user,SYSUTCDATETIME(),SYSUTCDATETIME());
            SELECT Id FROM dbo.SupportConversations WHERE UserId=@user;
            COMMIT;
            """ : "SELECT Id FROM dbo.SupportConversations WHERE UserId=@user", db);
        cmd.Parameters.Add(P("@user", userId));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task<long> ConversationUser(long id, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("SELECT UserId FROM dbo.SupportConversations WHERE Id=@id", db);
        cmd.Parameters.Add(P("@id", id));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task<IReadOnlyList<SupportMessage>> Messages(long conversationId, long after, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT TOP (100) Id,ConversationId,SenderId,Body,CreatedUtc,ReadUtc,AttachmentName,ByteLength
            FROM dbo.SupportMessages WHERE ConversationId=@id AND Id>@after ORDER BY Id
            """, db);
        cmd.Parameters.AddRange([P("@id", conversationId), P("@after", after)]);
        var result = new List<SupportMessage>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new SupportMessage(reader.GetInt64(0), reader.GetInt64(1),
            reader.GetInt64(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetDateTime(4),
            reader.IsDBNull(5) ? null : reader.GetDateTime(5), reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetInt64(7)));
        return result;
    }

    public async Task<long> Send(long conversationId, long senderId, string? body,
        string? filename, string? storage, string? contentType, long? size, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            INSERT dbo.SupportMessages(ConversationId,SenderId,Body,CreatedUtc,AttachmentName,StorageName,ContentType,ByteLength)
            OUTPUT INSERTED.Id VALUES(@conversation,@sender,@body,SYSUTCDATETIME(),@filename,@storage,@type,@size);
            UPDATE dbo.SupportConversations SET UpdatedUtc=SYSUTCDATETIME() WHERE Id=@conversation;
            """, db);
        cmd.Parameters.AddRange([P("@conversation", conversationId), P("@sender", senderId),
            P("@body", body), P("@filename", filename), P("@storage", storage),
            P("@type", contentType), P("@size", size)]);
        // OUTPUT is returned from the first statement; the second statement updates ordering.
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> MarkRead(long conversationId, bool admin, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand(admin ? """
            UPDATE m SET ReadUtc=SYSUTCDATETIME() FROM dbo.SupportMessages m
            JOIN dbo.SupportConversations c ON c.Id=m.ConversationId
            WHERE m.ConversationId=@id AND m.SenderId=c.UserId AND m.ReadUtc IS NULL
            """ : """
            UPDATE m SET ReadUtc=SYSUTCDATETIME() FROM dbo.SupportMessages m
            JOIN dbo.SupportConversations c ON c.Id=m.ConversationId
            WHERE m.ConversationId=@id AND m.SenderId<>c.UserId AND m.ReadUtc IS NULL
            """, db);
        cmd.Parameters.Add(P("@id", conversationId));
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<SupportThread>> Threads(string? search, int page, CancellationToken ct, string sort = "newest")
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT c.Id,c.UserId,u.Name,u.Username,lastMessage.CreatedUtc,
                (SELECT COUNT(*) FROM dbo.SupportMessages m WHERE m.ConversationId=c.Id AND m.SenderId=c.UserId AND m.ReadUtc IS NULL),
                COALESCE(NULLIF(lastMessage.Body,N''),lastMessage.AttachmentName)
            FROM dbo.SupportConversations c JOIN dbo.Users u ON u.Id=c.UserId
            CROSS APPLY (
                SELECT TOP(1) m.CreatedUtc,m.Body,m.AttachmentName
                FROM dbo.SupportMessages m
                WHERE m.ConversationId=c.Id
                ORDER BY m.CreatedUtc DESC,m.Id DESC
            ) lastMessage
            WHERE (@search=N'' OR u.Name LIKE N'%'+@search+N'%' OR u.Username LIKE N'%'+@search+N'%')
            ORDER BY CASE WHEN @oldest=1 THEN lastMessage.CreatedUtc END ASC,
                     CASE WHEN @oldest=0 THEN lastMessage.CreatedUtc END DESC,
                     c.Id DESC
            OFFSET @skip ROWS FETCH NEXT 50 ROWS ONLY
            """, db);
        cmd.Parameters.Add(P("@search", search ?? ""));
        cmd.Parameters.Add(P("@oldest", sort == "oldest" ? 1 : 0));
        cmd.Parameters.Add(P("@skip", (Math.Clamp(page, 1, 100000) - 1) * 50));
        var result = new List<SupportThread>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new SupportThread(reader.GetInt64(0),reader.GetInt64(1),
            reader.GetString(2),reader.GetString(3),reader.GetDateTime(4),reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetString(6)));
        return result;
    }

    public async Task<IReadOnlyList<SupportAttachment>> Attachments(string? search, int page, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT m.Id,c.Id,c.UserId,m.SenderId,u.Name,u.Username,m.AttachmentName,m.StorageName,
                m.ContentType,m.ByteLength,m.CreatedUtc
            FROM dbo.SupportMessages m JOIN dbo.SupportConversations c ON c.Id=m.ConversationId
            JOIN dbo.Users u ON u.Id=c.UserId WHERE m.StorageName IS NOT NULL AND
                (@search=N'' OR u.Name LIKE N'%'+@search+N'%' OR u.Username LIKE N'%'+@search+N'%' OR m.AttachmentName LIKE N'%'+@search+N'%')
            ORDER BY m.Id DESC
            OFFSET @skip ROWS FETCH NEXT 50 ROWS ONLY
            """, db);
        cmd.Parameters.Add(P("@search", search ?? ""));
        cmd.Parameters.Add(P("@skip", (Math.Clamp(page, 1, 100000) - 1) * 50));
        var result = new List<SupportAttachment>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(new SupportAttachment(reader.GetInt64(0),reader.GetInt64(1),
            reader.GetInt64(2),reader.GetInt64(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),
            reader.GetString(7),reader.GetString(8),reader.GetInt64(9),reader.GetDateTime(10)));
        return result;
    }

    public async Task<SupportAttachment?> Attachment(long id, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var cmd = new SqlCommand("""
            SELECT m.Id,c.Id,c.UserId,m.SenderId,u.Name,u.Username,m.AttachmentName,m.StorageName,
                m.ContentType,m.ByteLength,m.CreatedUtc
            FROM dbo.SupportMessages m JOIN dbo.SupportConversations c ON c.Id=m.ConversationId
            JOIN dbo.Users u ON u.Id=c.UserId WHERE m.Id=@id AND m.StorageName IS NOT NULL
            """, db);
        cmd.Parameters.Add(P("@id", id));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new SupportAttachment(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),
            r.GetInt64(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8),r.GetInt64(9),r.GetDateTime(10)) : null;
    }

    public async Task<string> SaveFile(IFormFile file, CancellationToken ct)
    {
        Directory.CreateDirectory(_root);
        var name = Guid.NewGuid().ToString("N");
        await using var output = new FileStream(Path.Combine(_root, name), FileMode.CreateNew, FileAccess.Write);
        await file.CopyToAsync(output, ct);
        return name;
    }
    public void DeleteFile(string name) { if (name.Length == 32) File.Delete(Path.Combine(_root, name)); }
    public string FilePath(string name) => Path.Combine(_root, name);
}
