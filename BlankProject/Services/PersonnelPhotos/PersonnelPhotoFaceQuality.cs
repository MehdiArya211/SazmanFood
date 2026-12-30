using OpenCvSharp;

namespace Food.Services.PersonnelPhotos;

internal sealed class PersonnelPhotoQualityException : InvalidOperationException
{
    internal PersonnelPhotoQualityException(string message, Exception? inner = null) : base(message, inner) { }
}

// فقط کنترل کیفیت و جهت سر؛ هیچ ویژگی شناسایی یا تطبیق هویت تولید نمی‌شود.
internal static class PersonnelPhotoFaceQuality
{
    internal const string ModelFile = "face_detection_yunet_2023mar.onnx";
    private const int InputSize = 320;
    private const double MaxRollDegrees = 12;
    private const double MaxNoseOffset = 0.22;
    private const double MaxMouthOffset = 0.30;

    internal static void EnsureFrontal(string path, string modelPath, ILogger logger)
    {
        if (!File.Exists(modelPath))
        {
            logger.LogError("Personnel photo face quality model is missing: {ModelPath}", modelPath);
            throw new PersonnelPhotoQualityException("امکان بررسی چهره روی سرور فراهم نیست؛ لطفاً با مدیر سامانه تماس بگیرید.");
        }

        try
        {
            // ImDecode reads the actual bytes and honors the EXIF orientation.
            // No photo is transmitted to an external service or retained here.
            using var image = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Color);
            if (image.Empty())
                throw new PersonnelPhotoQualityException("تصویر قابل خواندن نیست؛ لطفاً عکس دیگری انتخاب کنید.");

            // Preserve aspect ratio; distortion would invalidate the landmark geometry.
            var scale = InputSize / (double)Math.Max(image.Width, image.Height);
            var width = Math.Clamp((int)Math.Round(image.Width * scale), 1, InputSize);
            var height = Math.Clamp((int)Math.Round(image.Height * scale), 1, InputSize);
            using var canvas = new Mat(new Size(InputSize, InputSize), MatType.CV_8UC3, Scalar.Black);
            using var resized = new Mat();
            Cv2.Resize(image, resized, new Size(width, height));
            using (var roi = new Mat(canvas, new Rect((InputSize - width) / 2, (InputSize - height) / 2, width, height)))
                resized.CopyTo(roi);

            using var detector = FaceDetectorYN.Create(modelPath, "", new Size(InputSize, InputSize), 0.75f, 0.3f);
            using var faces = new Mat();
            detector.Detect(canvas, faces);

            if (faces.Empty() || faces.Rows == 0)
                throw new PersonnelPhotoQualityException("چهره‌ای واضح در عکس پیدا نشد؛ لطفاً عکس روشن و روبه‌رو، بدون پوشاندن صورت انتخاب کنید.");
            if (faces.Rows != 1)
                throw new PersonnelPhotoQualityException("بیش از یک چهره در عکس دیده می‌شود؛ لطفاً فقط عکس پرسنلی خودتان را انتخاب کنید.");
            if (faces.Cols < 15)
                throw new PersonnelPhotoQualityException("بررسی چهره کامل نشد؛ لطفاً عکس دیگری انتخاب کنید.");

            // YuNet: box (0-3), two eyes (4-7), nose (8-9), mouth corners (10-13), confidence (14).
            var values = Enumerable.Range(0, 15).Select(i => (double)faces.At<float>(0, i)).ToArray();
            var error = EvaluateLandmarks(values);
            if (error != null)
                throw new PersonnelPhotoQualityException(error);
        }
        catch (PersonnelPhotoQualityException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fail closed on missing/broken native runtime or invalid model, not as a successful validation.
            logger.LogError(ex, "Personnel photo face quality check failed.");
            throw new PersonnelPhotoQualityException("بررسی چهره انجام نشد؛ لطفاً دوباره تلاش کنید. اگر مشکل باقی ماند با مدیر سامانه تماس بگیرید.", ex);
        }
    }

    // Estimates head orientation from 2D landmarks (not identity, gaze or medical assessment).
    // Conservative thresholds intentionally allow small natural differences in facial geometry.
    internal static string? EvaluateLandmarks(double[] p)
    {
        const string unclear = "چهره در عکس کوچک یا نامشخص است؛ لطفاً از فاصلهٔ مناسب و با نور کافی عکس بگیرید.";
        if (p.Length < 15 || p.Any(v => !double.IsFinite(v)) || p[2] < 55 || p[3] < 55)
            return unclear;
        if (p[14] < 0.85)
            return "چهره به اندازه کافی واضح نیست؛ لطفاً عکس روشن‌تری انتخاب کنید.";

        // Order eye positions horizontally; the axis also removes natural image roll from yaw/pitch tests.
        var left = (X: p[4], Y: p[5]);
        var right = (X: p[6], Y: p[7]);
        if (left.X > right.X) (left, right) = (right, left);
        var dx = right.X - left.X;
        var dy = right.Y - left.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 18) return unclear;
        var roll = Math.Abs(Math.Atan2(dy, dx) * 180 / Math.PI);
        if (roll > MaxRollDegrees)
            return "سر شما در تصویر کج است؛ لطفاً سر را صاف نگه دارید و مستقیم به دوربین نگاه کنید.";

        var centerX = (left.X + right.X) / 2;
        var centerY = (left.Y + right.Y) / 2;
        var ux = dx / distance;
        var uy = dy / distance;
        double Horizontal(double x, double y) => ((x - centerX) * ux + (y - centerY) * uy) / distance;
        double Vertical(double x, double y) => (-(x - centerX) * uy + (y - centerY) * ux) / distance;

        var mouthX = (p[10] + p[12]) / 2;
        var mouthY = (p[11] + p[13]) / 2;
        if (Math.Abs(Horizontal(p[8], p[9])) > MaxNoseOffset ||
            Math.Abs(Horizontal(mouthX, mouthY)) > MaxMouthOffset)
            return "صورت شما به طرفین چرخیده است؛ لطفاً عکس کاملاً روبه‌رو بگیرید و به دوربین نگاه کنید.";

        var noseVertical = Vertical(p[8], p[9]);
        var mouthVertical = Vertical(mouthX, mouthY);
        if (mouthVertical <= 0.35 || mouthVertical > 1.8 ||
            (noseVertical / mouthVertical) is < 0.28 or > 0.80)
            return "زاویه عمودی صورت مناسب نیست؛ لطفاً سر را نه بالا و نه پایین بگیرید و دوربین را هم‌سطح چشم‌ها قرار دهید.";

        return null;
    }
}
