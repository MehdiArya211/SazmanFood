using System.Text.Json;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Food.Models.LoginGallery;

namespace Food.Services.LoginGallery;

public sealed class LoginGalleryStore
{
    public const long MaxImageBytes = 5L * 1024 * 1024;
    public const int DisplayImageWidth = 1000;
    public const int DisplayImageHeight = 1200;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly string _root;
    private readonly string _metadataPath;
    private readonly ILogger<LoginGalleryStore> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public LoginGalleryStore(IWebHostEnvironment environment, IConfiguration configuration, ILogger<LoginGalleryStore> logger)
    {
        _root = Path.GetFullPath(configuration["LoginGallery:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "LoginGallery"));
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (_root.Equals(webRoot, StringComparison.OrdinalIgnoreCase) ||
            _root.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("محل نگهداری تصاویر صفحه ورود باید بیرون از wwwroot باشد.");
        _metadataPath = Path.Combine(_root, "images.json");
        _logger = logger;
    }

    private string ImagePath(LoginGalleryImage image) => Path.Combine(_root, image.FileName);

    public IReadOnlyList<LoginGalleryImage> List(bool activeOnly = false)
    {
        Directory.CreateDirectory(_root);
        try
        {
            if (!File.Exists(_metadataPath)) return Array.Empty<LoginGalleryImage>();
            var records = JsonSerializer.Deserialize<List<LoginGalleryImage>>(File.ReadAllText(_metadataPath)) ?? new();
            return records.Where(x => File.Exists(ImagePath(x)) && (!activeOnly || x.IsActive))
                .OrderBy(x => x.SortOrder).ThenBy(x => x.CreatedUtc).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not read login gallery metadata.");
            return Array.Empty<LoginGalleryImage>();
        }
    }

    public LoginGalleryImage? Find(Guid id) => List().FirstOrDefault(x => x.Id == id);

    public async Task<LoginGalleryImage> SaveAsync(LoginGalleryForm form, CancellationToken cancellationToken)
    {
        var title = (form.Title ?? "").Trim();
        if (title.Length is < 1 or > 120) throw new InvalidOperationException("عنوان تصویر باید بین ۱ تا ۱۲۰ نویسه باشد.");
        if (form.Image != null && form.Image.Length > MaxImageBytes) throw new InvalidOperationException("حجم تصویر نباید بیشتر از ۵ مگابایت باشد.");

        await Gate.WaitAsync(cancellationToken);
        string? stagedPath = null;
        string? oldImagePath = null;
        try
        {
            var records = List().ToList();
            var current = form.Id.HasValue ? records.FirstOrDefault(x => x.Id == form.Id.Value) : null;
            if (form.Id.HasValue && current == null) throw new InvalidOperationException("تصویر موردنظر پیدا نشد.");
            if (current == null && (form.Image == null || form.Image.Length == 0)) throw new InvalidOperationException("انتخاب تصویر الزامی است.");

            var item = current ?? new LoginGalleryImage { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow };
            item.Title = title;
            item.SortOrder = form.SortOrder;
            item.IsActive = form.IsActive;
            if (form.Image is { Length: > 0 })
            {
                var tempName = ".pending-" + Guid.NewGuid().ToString("N");
                stagedPath = Path.Combine(_root, tempName);
                await using (var output = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await form.Image.CopyToAsync(output, cancellationToken);
                if (new FileInfo(stagedPath).Length != form.Image.Length) throw new InvalidOperationException("بارگذاری تصویر کامل نشد.");
                var (extension, contentType) = DetectImage(stagedPath);
                ValidateNormalizedImage(stagedPath, contentType);
                var newName = item.Id.ToString("N") + extension;
                var finalPath = Path.Combine(_root, newName);
                File.Move(stagedPath, finalPath, true);
                stagedPath = null;
                oldImagePath = current == null || current.FileName == newName ? null : ImagePath(current);
                item.FileName = newName;
                item.ContentType = contentType;
                item.Size = form.Image.Length;
            }
            if (current == null) records.Add(item);
            await WriteMetadataAsync(records, cancellationToken);
            if (oldImagePath != null && File.Exists(oldImagePath)) File.Delete(oldImagePath);
            return item;
        }
        finally
        {
            if (stagedPath != null && File.Exists(stagedPath)) File.Delete(stagedPath);
            Gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var records = List().ToList();
            var image = records.FirstOrDefault(x => x.Id == id);
            if (image == null) return false;
            records.Remove(image);
            await WriteMetadataAsync(records, cancellationToken);
            var path = ImagePath(image);
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        finally { Gate.Release(); }
    }

    public (byte[] Bytes, string ContentType)? Read(Guid id, bool activeOnly = false)
    {
        var image = List().FirstOrDefault(x => x.Id == id && (!activeOnly || x.IsActive));
        if (image == null) return null;
        return (File.ReadAllBytes(ImagePath(image)), image.ContentType);
    }

    private async Task WriteMetadataAsync(List<LoginGalleryImage> records, CancellationToken cancellationToken)
    {
        var temp = _metadataPath + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(records, JsonOptions), cancellationToken);
        File.Move(temp, _metadataPath, true);
    }

    private static (string Extension, string ContentType) DetectImage(string path)
    {
        Span<byte> header = stackalloc byte[12];
        using var stream = File.OpenRead(path);
        var read = stream.Read(header);
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return (".jpg", "image/jpeg");
        if (read >= 8 && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return (".png", "image/png");
        if (read >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8)) return (".webp", "image/webp");
        throw new InvalidOperationException("فرمت تصویر معتبر نیست؛ فقط JPG، PNG یا WebP قابل بارگذاری است.");
    }

    private static void ValidateNormalizedImage(string path, string contentType)
    {
        if (contentType != "image/jpeg")
            throw new InvalidOperationException("تصویر قبل از بارگذاری باید به JPG با اندازهٔ ۱۰۰۰ × ۱۲۰۰ پیکسل تبدیل شود. فایل را از همین صفحه دوباره انتخاب کنید.");

        try
        {
            using var image = Image.FromFile(path);
            if (image.RawFormat.Guid != ImageFormat.Jpeg.Guid ||
                image.Width != DisplayImageWidth || image.Height != DisplayImageHeight)
                throw new InvalidOperationException("اندازهٔ تصویر باید ۱۰۰۰ × ۱۲۰۰ پیکسل باشد. فایل را از همین صفحه دوباره انتخاب کنید.");
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or ExternalException)
        {
            throw new InvalidOperationException("تصویر JPG معتبر نیست یا قابل خواندن نیست.", ex);
        }
    }
}
