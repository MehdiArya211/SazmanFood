using System.Data;
using System.Data.Common;
using Food.Models.Notifications;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Food.Services.Notifications;

public sealed class FoodNotificationStore
{
    public const long MaxImageBytes = 10L * 1024 * 1024;
    public const long MaxAttachmentBytes = 25L * 1024 * 1024;

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".msi", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".hta",
        ".html", ".htm", ".svg", ".scr", ".jar", ".php", ".aspx", ".cshtml", ".sh"
    };

    private readonly ApplicationContext _db;
    private readonly string _root;
    private readonly ILogger<FoodNotificationStore> _logger;

    public FoodNotificationStore(ApplicationContext db, IWebHostEnvironment environment,
        IConfiguration configuration, ILogger<FoodNotificationStore> logger)
    {
        _db = db;
        _logger = logger;
        _root = Path.GetFullPath(configuration["FoodNotifications:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "FoodNotifications"));
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (_root.Equals(webRoot, StringComparison.OrdinalIgnoreCase) ||
            _root.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("محل ذخیرهٔ پیوست اعلان باید بیرون از wwwroot باشد.");
    }

    private string DirectoryFor(Guid id) => Path.Combine(_root, id.ToString("N"));
    private string FilePath(Guid id, string? storedName) =>
        Path.Combine(DirectoryFor(id), Path.GetFileName(storedName ?? ""));

    private async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static DbParameter AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    private static string? ReadString(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static long? ReadNullableLong(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);

    private static DateTime? ReadNullableDate(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);

    private static FoodNotificationItem ReadItem(DbDataReader reader, bool hasReadCount = false)
    {
        return new FoodNotificationItem(
            reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetDateTime(3),
            reader.GetBoolean(4), ReadNullableDate(reader, 5), ReadString(reader, 6), ReadString(reader, 7),
            ReadNullableLong(reader, 8), ReadString(reader, 9), ReadString(reader, 10), ReadNullableLong(reader, 11),
            hasReadCount && !reader.IsDBNull(12) ? reader.GetInt32(12) : 0);
    }

    private const string ItemColumns = "n.Id,n.Title,n.Body,n.CreatedAtUtc,CONVERT(bit,CASE WHEN r.UserId IS NULL THEN 0 ELSE 1 END),r.ReadAtUtc,n.ImageOriginalName,n.ImageStoredName,n.ImageSize,n.AttachmentOriginalName,n.AttachmentStoredName,n.AttachmentSize";

    public async Task<IReadOnlyList<FoodNotificationItem>> ListForAdminAsync(CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT n.Id,n.Title,n.Body,n.CreatedAtUtc,CONVERT(bit,0),CAST(NULL AS datetime2),
                   n.ImageOriginalName,n.ImageStoredName,n.ImageSize,
                   n.AttachmentOriginalName,n.AttachmentStoredName,n.AttachmentSize,
                   (SELECT COUNT(*) FROM dbo.FoodNotificationReads allReads WHERE allReads.NotificationId=n.Id)
            FROM dbo.FoodNotifications n
            ORDER BY n.CreatedAtUtc DESC, n.Id DESC;
            """;
        var items = new List<FoodNotificationItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) items.Add(ReadItem(reader, hasReadCount: true));
        return items;
    }

    public async Task<IReadOnlyList<FoodNotificationItem>> ListForUserAsync(long userId, CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ItemColumns}
            FROM dbo.FoodNotifications n
            LEFT JOIN dbo.FoodNotificationReads r ON r.NotificationId=n.Id AND r.UserId=@userId
            WHERE n.IsActive=1
            ORDER BY n.CreatedAtUtc DESC, n.Id DESC;
            """;
        AddParameter(command, "@userId", userId);
        var items = new List<FoodNotificationItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) items.Add(ReadItem(reader));
        return items;
    }

    public async Task<FoodNotificationItem?> NextUnreadAsync(long userId, CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP (1) {ItemColumns}
            FROM dbo.FoodNotifications n
            LEFT JOIN dbo.FoodNotificationReads r ON r.NotificationId=n.Id AND r.UserId=@userId
            WHERE n.IsActive=1 AND r.UserId IS NULL
            ORDER BY n.CreatedAtUtc, n.Id;
            """;
        AddParameter(command, "@userId", userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadItem(reader) : null;
    }

    public async Task<FoodNotificationItem?> GetForUserAsync(Guid id, long userId, CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {ItemColumns}
            FROM dbo.FoodNotifications n
            LEFT JOIN dbo.FoodNotificationReads r ON r.NotificationId=n.Id AND r.UserId=@userId
            WHERE n.Id=@id AND n.IsActive=1;
            """;
        AddParameter(command, "@id", id);
        AddParameter(command, "@userId", userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadItem(reader) : null;
    }

    public async Task<bool> MarkReadAsync(Guid id, long userId, CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO dbo.FoodNotificationReads (NotificationId, UserId, ReadAtUtc)
            SELECT @id, @userId, SYSUTCDATETIME()
            WHERE EXISTS (SELECT 1 FROM dbo.FoodNotifications WHERE Id=@id AND IsActive=1)
              AND NOT EXISTS (SELECT 1 FROM dbo.FoodNotificationReads WHERE NotificationId=@id AND UserId=@userId);
            SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.FoodNotifications WHERE Id=@id AND IsActive=1) THEN 1 ELSE 0 END;
            """;
        AddParameter(command, "@id", id);
        AddParameter(command, "@userId", userId);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture) == 1;
    }

    public async Task<FoodNotificationItem> CreateAsync(FoodNotificationForm form, long creatorId,
        CancellationToken cancellationToken = default)
    {
        var title = (form.Title ?? "").Trim();
        var body = (form.Body ?? "").Trim();
        if (title.Length is < 1 or > 200 || body.Length is < 1 or > 20000)
            throw new InvalidOperationException("عنوان و متن اعلان را کامل و در محدودهٔ مجاز وارد کنید.");
        if (form.Image is { Length: > MaxImageBytes })
            throw new InvalidOperationException("حجم عکس اعلان نباید بیشتر از ۱۰ مگابایت باشد.");
        if (form.Attachment is { Length: > MaxAttachmentBytes })
            throw new InvalidOperationException("حجم فایل پیوست نباید بیشتر از ۲۵ مگابایت باشد.");
        if (form.Image is { Length: 0 } || form.Attachment is { Length: 0 })
            throw new InvalidOperationException("فایل انتخاب‌شده خالی است؛ فایل دیگری انتخاب کنید.");
        if ((form.Image?.Length ?? 0) + (form.Attachment?.Length ?? 0) > MaxImageBytes + MaxAttachmentBytes)
            throw new InvalidOperationException("حجم مجموع فایل‌های اعلان بیش از حد مجاز است.");

        Directory.CreateDirectory(_root);
        var id = Guid.NewGuid();
        var staging = Path.Combine(_root, ".pending-" + id.ToString("N"));
        var finalDirectory = DirectoryFor(id);
        string? imageStoredName = null;
        string? imageOriginalName = null;
        long? imageSize = null;
        string? attachmentStoredName = null;
        string? attachmentOriginalName = null;
        long? attachmentSize = null;
        try
        {
            Directory.CreateDirectory(staging);
            if (form.Image != null)
            {
                imageOriginalName = CleanFileName(form.Image.FileName);
                var temporaryImage = Path.Combine(staging, "image.upload");
                await CopyUploadAsync(form.Image, temporaryImage, cancellationToken);
                var extension = DetectImageExtension(temporaryImage, form.Image.FileName);
                imageStoredName = "image" + extension;
                File.Move(temporaryImage, Path.Combine(staging, imageStoredName));
                imageSize = form.Image.Length;
            }
            if (form.Attachment != null)
            {
                attachmentOriginalName = CleanFileName(form.Attachment.FileName);
                ValidateAttachmentExtension(form.Attachment.FileName);
                attachmentStoredName = "attachment.bin";
                await CopyUploadAsync(form.Attachment, Path.Combine(staging, attachmentStoredName), cancellationToken);
                attachmentSize = form.Attachment.Length;
            }

            Directory.Move(staging, finalDirectory);
            var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO dbo.FoodNotifications
                    (Id, Title, Body, CreatedBy, CreatedAtUtc, IsActive,
                     ImageOriginalName, ImageStoredName, ImageSize,
                     AttachmentOriginalName, AttachmentStoredName, AttachmentSize)
                VALUES
                    (@id, @title, @body, @creatorId, SYSUTCDATETIME(), 1,
                     @imageOriginalName, @imageStoredName, @imageSize,
                     @attachmentOriginalName, @attachmentStoredName, @attachmentSize);
                """;
            AddParameter(command, "@id", id);
            AddParameter(command, "@title", title);
            AddParameter(command, "@body", body);
            AddParameter(command, "@creatorId", creatorId);
            AddParameter(command, "@imageOriginalName", imageOriginalName);
            AddParameter(command, "@imageStoredName", imageStoredName);
            AddParameter(command, "@imageSize", imageSize);
            AddParameter(command, "@attachmentOriginalName", attachmentOriginalName);
            AddParameter(command, "@attachmentStoredName", attachmentStoredName);
            AddParameter(command, "@attachmentSize", attachmentSize);
            await command.ExecuteNonQueryAsync(cancellationToken);

            return new FoodNotificationItem(id, title, body, DateTime.UtcNow, false, null,
                imageOriginalName, imageStoredName, imageSize,
                attachmentOriginalName, attachmentStoredName, attachmentSize);
        }
        catch
        {
            if (Directory.Exists(finalDirectory))
                try { Directory.Delete(finalDirectory, recursive: true); }
                catch (IOException cleanupError) { _logger.LogWarning(cleanupError, "Failed to clean an incomplete notification upload {NotificationId}", id); }
            throw;
        }
        finally
        {
            if (Directory.Exists(staging))
                try { Directory.Delete(staging, recursive: true); }
                catch (IOException cleanupError) { _logger.LogWarning(cleanupError, "Failed to clean a temporary notification upload {NotificationId}", id); }
        }
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.FoodNotifications WHERE Id=@id;";
        AddParameter(command, "@id", id);
        var deleted = await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        if (deleted && Directory.Exists(DirectoryFor(id)))
        {
            try { Directory.Delete(DirectoryFor(id), recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { _logger.LogError(ex, "Notification record deleted but its attachment folder could not be removed. NotificationId: {NotificationId}", id); }
        }
        return deleted;
    }

    public string ImagePath(FoodNotificationItem item) => FilePath(item.Id, item.ImageStoredName);
    public string AttachmentPath(FoodNotificationItem item) => FilePath(item.Id, item.AttachmentStoredName);

    private static async Task CopyUploadAsync(IFormFile upload, string destination, CancellationToken cancellationToken)
    {
        await using var source = upload.OpenReadStream();
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await source.CopyToAsync(target, cancellationToken);
        if (target.Length != upload.Length)
            throw new InvalidOperationException("فایل به‌طور کامل دریافت نشد؛ دوباره تلاش کنید.");
    }

    private static string DetectImageExtension(string path, string originalName)
    {
        var extension = Path.GetExtension(originalName).ToLowerInvariant();
        using var stream = File.OpenRead(path);
        var header = new byte[12];
        var count = stream.Read(header);
        bool Starts(params byte[] bytes) => count >= bytes.Length && header.Take(bytes.Length).SequenceEqual(bytes);
        if ((extension is ".jpg" or ".jpeg") && Starts(0xFF, 0xD8, 0xFF)) return ".jpg";
        if (extension == ".png" && Starts(137, 80, 78, 71, 13, 10, 26, 10)) return ".png";
        if (extension == ".webp" && count == 12 && Starts(82, 73, 70, 70) &&
            header.Skip(8).SequenceEqual(new byte[] { 87, 69, 66, 80 })) return ".webp";
        throw new InvalidOperationException("عکس باید JPG، PNG یا WebP باشد و محتوای فایل با پسوند آن مطابقت داشته باشد.");
    }

    private static void ValidateAttachmentExtension(string name)
    {
        var extension = Path.GetExtension(name);
        if (BlockedExtensions.Contains(extension))
            throw new InvalidOperationException("این نوع فایل برای پیوست اعلان مجاز نیست.");
    }

    private static string CleanFileName(string? name)
    {
        var fileName = Path.GetFileName((name ?? "").Replace('\\', '/'));
        var cleaned = new string(fileName.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length == 0) cleaned = "فایل پیوست";
        return cleaned.Length > 200 ? cleaned[^200..] : cleaned;
    }
}
