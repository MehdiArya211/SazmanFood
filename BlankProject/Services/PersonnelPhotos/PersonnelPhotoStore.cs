using System.Text.Json;
using Food.Models.PersonnelPhotos;

namespace Food.Services.PersonnelPhotos;

public sealed class PersonnelPhotoStore
{
    public const long MinPhotoBytes = 30L * 1024;
    public const long MaxPhotoBytes = 800L * 1024;
    private readonly string _root;
    private readonly string _faceQualityModel;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger<PersonnelPhotoStore> _logger;

    public PersonnelPhotoStore(IWebHostEnvironment environment, IConfiguration configuration, ILogger<PersonnelPhotoStore> logger)
    {
        _root = Path.GetFullPath(configuration["PersonnelPhotos:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "PersonnelPhotos"));
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (_root.Equals(webRoot, StringComparison.OrdinalIgnoreCase) ||
            _root.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("محل نگهداری عکس پرسنل باید بیرون از wwwroot باشد.");
        _logger = logger;
        _faceQualityModel = Path.Combine(environment.ContentRootPath, "Models", "FaceQuality", PersonnelPhotoFaceQuality.ModelFile);
    }

    private string DirectoryFor(Guid id) => Path.Combine(_root, id.ToString("N"));
    private string RegistrationMarker(long userId) => Path.Combine(_root, ".registered-user-" + userId + ".lock");
    public string PhotoPath(PersonnelPhoto photo) => Path.Combine(DirectoryFor(photo.Id), photo.PhotoName);
    public string InfoPath(PersonnelPhoto photo) => Path.Combine(DirectoryFor(photo.Id), photo.PersonnelCode + ".json");

    public bool HasSubmitted(long userId) =>
        File.Exists(RegistrationMarker(userId)) || List().Any(photo => photo.UploadedBy == userId);

    public static string NormalizeCode(string? input)
    {
        return new string((input ?? "").Trim().Select(c => c >= '۰' && c <= '۹' ? (char)('0' + c - '۰') :
            c >= '٠' && c <= '٩' ? (char)('0' + c - '٠') : c).ToArray());
    }

    public IReadOnlyList<PersonnelPhoto> List()
    {
        Directory.CreateDirectory(_root);
        var result = new List<PersonnelPhoto>();
        foreach (var directory in Directory.EnumerateDirectories(_root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var id)) continue;
            try
            {
                var info = Directory.EnumerateFiles(directory, "*.json").SingleOrDefault();
                if (info == null) continue;
                var photo = JsonSerializer.Deserialize<PersonnelPhoto>(File.ReadAllText(info));
                if (photo != null && photo.Id == id && File.Exists(PhotoPath(photo))) result.Add(photo);
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            { _logger.LogWarning(ex, "Could not read personnel photo metadata. Id: {PhotoId}", id); }
        }
        return result;
    }

    public PersonnelPhoto? Find(Guid id)
    {
        var directory = DirectoryFor(id);
        if (!Directory.Exists(directory)) return null;
        var info = Directory.EnumerateFiles(directory, "*.json").SingleOrDefault();
        if (info == null) return null;
        var photo = JsonSerializer.Deserialize<PersonnelPhoto>(File.ReadAllText(info));
        return photo != null && photo.Id == id && File.Exists(PhotoPath(photo)) ? photo : null;
    }

    public PersonnelPhoto? FindByUser(long userId)
        => List().Where(p => p.UploadedBy == userId)
            .OrderByDescending(p => p.CreatedUtc)
            .FirstOrDefault();

    public async Task<PersonnelPhoto> SaveAsync(PersonnelPhotoForm form, long userId, CancellationToken cancellation,
        bool allowOwnReplace = false)
    {
        var code = NormalizeCode(form.PersonnelCode);
        if (code.Length is < 1 or > 20 || code.Any(c => c < '0' || c > '9'))
            throw new InvalidOperationException("کد پرسنلی معتبر نیست.");
        var firstName = (form.FirstName ?? "").Trim();
        var lastName = (form.LastName ?? "").Trim();
        if (firstName.Length is < 1 or > 80 || lastName.Length is < 1 or > 80)
            throw new InvalidOperationException("نام و نام خانوادگی الزامی هستند و هر کدام باید حداکثر ۸۰ نویسه باشند.");
        if (form.Photo == null || form.Photo.Length <= 0)
            throw new InvalidOperationException("عکس الزامی است.");
        if (form.Photo.Length < MinPhotoBytes)
            throw new InvalidOperationException("حجم عکس کمتر از ۳۰ کیلوبایت است؛ عکس بزرگ‌تری انتخاب کنید.");
        if (form.Photo.Length > MaxPhotoBytes)
            throw new InvalidOperationException("حجم عکس بیشتر از ۸۰۰ کیلوبایت است؛ عکس کوچک‌تری انتخاب کنید.");

        await _gate.WaitAsync(cancellation);
        var staging = "";
        try
        {
            var all = List();
            var existingOwn = all.FirstOrDefault(p => p.UploadedBy == userId);
            var existingCode = all.FirstOrDefault(p => p.PersonnelCode == code);
            if (existingCode != null && existingCode.UploadedBy != userId)
                throw new InvalidOperationException("برای این کد پرسنلی قبلاً عکس ثبت شده است؛ برای بررسی یا اصلاح، با مدیر سامانه تماس بگیرید.");

            var existing = existingOwn ?? (existingCode?.UploadedBy == userId ? existingCode : null);
            if (existing != null)
            {
                if (!allowOwnReplace)
                    throw new InvalidOperationException("شما قبلاً یک‌بار اطلاعات و عکس خود را ثبت کرده‌اید؛ امکان ثبت دوباره وجود ندارد.");
                return await ReplaceOwnAsync(existing, form, firstName, lastName, code, cancellation);
            }

            var id = Guid.NewGuid();
            staging = Path.Combine(_root, ".pending-" + id.ToString("N"));
            Directory.CreateDirectory(staging);
            var temporary = Path.Combine(staging, "photo.tmp");
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await form.Photo.CopyToAsync(stream, cancellation);
            if (new FileInfo(temporary).Length != form.Photo.Length)
                throw new InvalidOperationException("عکس به‌طور کامل دریافت نشده است؛ دوباره تلاش کنید.");
            var (extension, contentType) = DetectPhoto(temporary, form.Photo.FileName);
            EnsurePortraitOrientation(temporary);
            PersonnelPhotoFaceQuality.EnsureFrontal(temporary, _faceQualityModel, _logger);
            var record = new PersonnelPhoto(id, firstName, lastName, code, code + extension,
                contentType, form.Photo.Length, DateTime.UtcNow, userId);
            File.Move(temporary, Path.Combine(staging, record.PhotoName));
            await File.WriteAllTextAsync(Path.Combine(staging, code + ".json"), JsonSerializer.Serialize(record,
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) }), cancellation);
            Directory.Move(staging, DirectoryFor(id));
            await File.WriteAllTextAsync(RegistrationMarker(userId), DateTime.UtcNow.ToString("O"), cancellation);
            return record;
        }
        finally
        {
            if (staging.Length > 0 && Directory.Exists(staging))
                try { Directory.Delete(staging, true); }
                catch (IOException ex) { _logger.LogWarning(ex, "Could not clean incomplete personnel photo"); }
            _gate.Release();
        }
    }

    private async Task<PersonnelPhoto> ReplaceOwnAsync(
        PersonnelPhoto existing,
        PersonnelPhotoForm form,
        string firstName,
        string lastName,
        string code,
        CancellationToken cancellation)
    {
        var directory = DirectoryFor(existing.Id);
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, ".photo.replace.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                await form.Photo!.CopyToAsync(stream, cancellation);
            if (new FileInfo(temporary).Length != form.Photo.Length)
                throw new InvalidOperationException("عکس به‌طور کامل دریافت نشده است؛ دوباره تلاش کنید.");
            var (extension, contentType) = DetectPhoto(temporary, form.Photo.FileName);
            EnsurePortraitOrientation(temporary);
            PersonnelPhotoFaceQuality.EnsureFrontal(temporary, _faceQualityModel, _logger);
            var photoName = code + extension;
            var finalPhoto = Path.Combine(directory, photoName);
            if (File.Exists(PhotoPath(existing)) &&
                !string.Equals(PhotoPath(existing), finalPhoto, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(PhotoPath(existing)); }
                catch (IOException ex) { _logger.LogWarning(ex, "Could not remove previous personnel photo file"); }
            }
            File.Move(temporary, finalPhoto, overwrite: true);
            var record = new PersonnelPhoto(existing.Id, firstName, lastName, code, photoName,
                contentType, form.Photo.Length, DateTime.UtcNow, existing.UploadedBy);
            foreach (var oldInfo in Directory.EnumerateFiles(directory, "*.json"))
            {
                try { File.Delete(oldInfo); }
                catch (IOException ex) { _logger.LogWarning(ex, "Could not remove previous personnel photo metadata"); }
            }
            await File.WriteAllTextAsync(Path.Combine(directory, code + ".json"), JsonSerializer.Serialize(record,
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) }), cancellation);
            await File.WriteAllTextAsync(RegistrationMarker(existing.UploadedBy), DateTime.UtcNow.ToString("O"), cancellation);
            return record;
        }
        finally
        {
            if (File.Exists(temporary))
                try { File.Delete(temporary); }
                catch (IOException) { }
        }
    }

    private static (string Extension, string ContentType) DetectPhoto(string path, string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        using var stream = File.OpenRead(path);
        var header = new byte[12];
        var count = stream.Read(header);
        bool Starts(params byte[] value) => count >= value.Length && header.Take(value.Length).SequenceEqual(value);
        if ((extension is ".jpg" or ".jpeg") && Starts(255, 216, 255)) return (".jpg", "image/jpeg");
        if (extension == ".png" && Starts(137, 80, 78, 71, 13, 10, 26, 10)) return (".png", "image/png");
        if (extension == ".webp" && count == 12 && Starts(82, 73, 70, 70) && header.Skip(8).SequenceEqual(new byte[] { 87, 69, 66, 80 })) return (".webp", "image/webp");
        throw new InvalidOperationException("فقط عکس با فرمت JPG، PNG یا WebP پذیرفته می‌شود. محتوای فایل باید با نوع عکس مطابقت داشته باشد.");
    }

    private static void EnsurePortraitOrientation(string path)
    {
        if (!OperatingSystem.IsWindows())
            throw new InvalidOperationException("بررسی جهت عکس روی این سرور پشتیبانی نمی‌شود.");

        try
        {
            using var image = System.Drawing.Image.FromFile(path);
            var width = image.Width;
            var height = image.Height;
            // Protect the native image decoder from disproportionately large compressed photos.
            if (width > 6000 || height > 6000 || (long)width * height > 20_000_000)
                throw new InvalidOperationException("ابعاد عکس بیش از حد بزرگ است؛ لطفاً عکس با وضوح کمتری انتخاب کنید.");
            // EXIF 0x0112: values 5–8 mean the displayed photo is rotated 90°/270°.
            const int orientationId = 0x0112;
            if (Array.IndexOf(image.PropertyIdList, orientationId) >= 0)
            {
                var orientation = image.GetPropertyItem(orientationId)?.Value;
                if (orientation is { Length: > 0 } && orientation[0] is >= 5 and <= 8)
                    (width, height) = (height, width);
            }

            if (width > height)
                throw new InvalidOperationException("عکس نباید افقی باشد؛ لطفاً عکس عمودی (پرتره) انتخاب کنید.");
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            throw new InvalidOperationException("بررسی جهت عکس انجام نشد؛ فایل را دوباره انتخاب کنید.", ex);
        }
    }

    public async Task DeleteAsync(Guid id, long userId, bool isAdmin)
    {
        await _gate.WaitAsync();
        try
        {
            var record = Find(id);
            if (record == null || (!isAdmin && record.UploadedBy != userId))
                throw new InvalidOperationException("ثبت موردنظر پیدا نشد یا اجازهٔ حذف آن را ندارید.");
            // Keep a permanent lock for the original submitter, even if an administrator
            // later removes the photo record.
            Directory.CreateDirectory(_root);
            if (!File.Exists(RegistrationMarker(record.UploadedBy)))
                File.WriteAllText(RegistrationMarker(record.UploadedBy), DateTime.UtcNow.ToString("O"));
            Directory.Delete(DirectoryFor(id), true);
        }
        finally { _gate.Release(); }
    }
}
