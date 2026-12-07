using System.Text.Json;
using Food.Models.Files;

namespace Food.Services.Files;

// Random storage names and separate metadata keep uploaded programs outside the web root.
public sealed class ManagedFileStore
{
    public const int ChunkBytes = 5 * 1024 * 1024;
    public const long MaxFileBytes = 250L * 1024 * 1024;
    private readonly string _root;
    private readonly ILogger<ManagedFileStore> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private sealed record Upload(Guid Id, string Name, long Size, DateTime StartedUtc, long UserId, string UserName);

    public ManagedFileStore(IWebHostEnvironment environment, IConfiguration configuration, ILogger<ManagedFileStore> logger)
    {
        _root = Path.GetFullPath(configuration["FileManager:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "ManagedFiles"));
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (_root.Equals(webRoot, StringComparison.OrdinalIgnoreCase) ||
            _root.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("محل ذخیرهٔ مدیریت فایل باید بیرون از wwwroot باشد.");
        _logger = logger;
    }

    private string UploadPath(Guid id) => Path.Combine(_root, ".uploads", id.ToString("N"));
    private string MetadataPath(Guid id) => Path.Combine(_root, id.ToString("N") + ".json");
    public string DataPath(Guid id) => Path.Combine(_root, id.ToString("N") + ".bin");

    private static string CleanName(string name)
    {
        var clean = Path.GetFileName((name ?? "").Replace('\\', '/'));
        clean = new string(clean.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length is 0 or > 180 || clean is "." or "..")
            throw new InvalidOperationException("نام فایل معتبر نیست؛ حداکثر ۱۸۰ نویسه مجاز است.");
        return clean;
    }

    private Upload ReadUpload(Guid id, long userId)
    {
        var path = Path.Combine(UploadPath(id), "upload.json");
        if (!File.Exists(path)) throw new InvalidOperationException("بارگذاری پیدا نشد؛ دوباره فایل را انتخاب کنید.");
        var upload = JsonSerializer.Deserialize<Upload>(File.ReadAllText(path))!;
        if (upload.UserId != userId || upload.StartedUtc < DateTime.UtcNow.AddHours(-24))
            throw new InvalidOperationException("مهلت این بارگذاری تمام شده یا متعلق به حساب دیگری است.");
        return upload;
    }

    public async Task<Guid> StartAsync(string name, long size, long userId, string userName)
    {
        name = CleanName(name);
        if (size <= 0 || size > MaxFileBytes) throw new InvalidOperationException("حجم هر فایل باید بین ۱ بایت و ۲۵۰ مگابایت باشد.");
        await _gate.WaitAsync();
        try
        {
            var temporary = Path.Combine(_root, ".uploads");
            Directory.CreateDirectory(temporary);
            foreach (var old in Directory.EnumerateDirectories(temporary))
            {
                if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddHours(-24))
                    try { Directory.Delete(old, true); }
                    catch (IOException ex) { _logger.LogWarning(ex, "Could not remove expired file upload"); }
            }
            var id = Guid.NewGuid();
            Directory.CreateDirectory(UploadPath(id));
            await File.WriteAllTextAsync(Path.Combine(UploadPath(id), "upload.json"),
                JsonSerializer.Serialize(new Upload(id, name, size, DateTime.UtcNow, userId, userName)));
            return id;
        }
        finally { _gate.Release(); }
    }

    public async Task WriteChunkAsync(Guid id, int index, long userId, IFormFile chunk, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            var upload = ReadUpload(id, userId);
            var count = (int)((upload.Size + ChunkBytes - 1) / ChunkBytes);
            if (index < 0 || index >= count || chunk == null ||
                chunk.Length != Math.Min(ChunkBytes, upload.Size - (long)index * ChunkBytes))
                throw new InvalidOperationException("بخش دریافتی فایل معتبر نیست.");
            var path = Path.Combine(UploadPath(id), index + ".part");
            try
            {
                await using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    await chunk.CopyToAsync(stream, cancellation);
                File.Move(path + ".tmp", path, true);
            }
            finally { if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp"); }
        }
        finally { _gate.Release(); }
    }

    public async Task<ManagedFile> CompleteAsync(Guid id, long userId, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            var upload = ReadUpload(id, userId);
            var count = (int)((upload.Size + ChunkBytes - 1) / ChunkBytes);
            var staged = DataPath(id) + ".tmp";
            try
            {
                await using (var output = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    for (var i = 0; i < count; i++)
                    {
                        var part = Path.Combine(UploadPath(id), i + ".part");
                        if (!File.Exists(part) || new FileInfo(part).Length != Math.Min(ChunkBytes, upload.Size - (long)i * ChunkBytes))
                            throw new InvalidOperationException("همهٔ بخش‌های فایل دریافت نشده‌اند؛ دوباره بارگذاری کنید.");
                        await using var input = File.OpenRead(part);
                        await input.CopyToAsync(output, cancellation);
                    }
                }
                var (category, contentType) = Detect(upload.Name, staged);
                var file = new ManagedFile(id, upload.Name, upload.Size, DateTime.UtcNow, userId, upload.UserName, category, contentType);
                // Publish metadata last; incomplete uploads never appear in the list.
                await File.WriteAllTextAsync(MetadataPath(id) + ".tmp", JsonSerializer.Serialize(file), cancellation);
                File.Move(staged, DataPath(id));
                File.Move(MetadataPath(id) + ".tmp", MetadataPath(id));
                try { Directory.Delete(UploadPath(id), true); }
                catch (IOException ex) { _logger.LogWarning(ex, "Could not clean completed upload {Id}", id); }
                return file;
            }
            catch
            {
                File.Delete(staged);
                File.Delete(MetadataPath(id) + ".tmp");
                if (!File.Exists(MetadataPath(id))) File.Delete(DataPath(id));
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    // Only recognized raster images and PDFs are rendered; HTML/SVG/programs download as attachments.
    private static (string Category, string ContentType) Detect(string name, string path)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        using var stream = File.OpenRead(path);
        var bytes = new byte[12];
        var length = stream.Read(bytes);
        bool Starts(params byte[] signature) => length >= signature.Length && bytes.Take(signature.Length).SequenceEqual(signature);
        if ((ext is ".jpg" or ".jpeg") && Starts(255, 216, 255)) return ("images", "image/jpeg");
        if (ext == ".png" && Starts(137, 80, 78, 71, 13, 10, 26, 10)) return ("images", "image/png");
        if (ext == ".gif" && Starts(71, 73, 70, 56)) return ("images", "image/gif");
        if (ext == ".webp" && length == 12 && Starts(82, 73, 70, 70) && bytes.Skip(8).SequenceEqual(new byte[] { 87, 69, 66, 80 })) return ("images", "image/webp");
        if (ext == ".pdf" && Starts(37, 80, 68, 70, 45)) return ("documents", "application/pdf");
        var category = ext switch
        {
            ".exe" or ".msi" or ".msix" or ".apk" or ".cmd" or ".bat" or ".ps1" => "programs",
            ".zip" or ".rar" or ".7z" or ".gz" or ".tar" => "archives",
            ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".csv" => "documents",
            _ => "other"
        };
        return (category, "application/octet-stream");
    }

    public IReadOnlyList<ManagedFile> List()
    {
        Directory.CreateDirectory(_root);
        var result = new List<ManagedFile>();
        foreach (var path in Directory.EnumerateFiles(_root, "*.json"))
        {
            try
            {
                var file = JsonSerializer.Deserialize<ManagedFile>(File.ReadAllText(path));
                if (file != null && File.Exists(DataPath(file.Id))) result.Add(file);
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            { _logger.LogWarning(ex, "Could not read managed file metadata {Path}", path); }
        }
        return result;
    }

    public ManagedFile? Find(Guid id)
    {
        if (!File.Exists(MetadataPath(id)) || !File.Exists(DataPath(id))) return null;
        return JsonSerializer.Deserialize<ManagedFile>(File.ReadAllText(MetadataPath(id)));
    }

    public async Task DeleteAsync(Guid id)
    {
        await _gate.WaitAsync();
        try { File.Delete(DataPath(id)); File.Delete(MetadataPath(id)); }
        finally { _gate.Release(); }
    }

    public async Task CancelAsync(Guid id, long userId)
    {
        await _gate.WaitAsync();
        try { ReadUpload(id, userId); Directory.Delete(UploadPath(id), true); }
        finally { _gate.Release(); }
    }
}
