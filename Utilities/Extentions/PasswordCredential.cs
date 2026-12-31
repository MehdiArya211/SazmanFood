using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Utilities.Extentions;

namespace Utilities;

/// <summary>هش نسخه‌دار رمز با فرمت متنی استاندارد؛ هش‌های قدیمی فقط برای اعتبارسنجی حفظ می‌شوند.</summary>
public static class PasswordCredential
{
    private const string Prefix = "identity-v3$";
    private static readonly PasswordHasher<object> Hasher = new(
        Options.Create(new PasswordHasherOptions { IterationCount = 220_000 }));
    private static readonly object Context = new();

    public static string Normalize(string password) => password?.Trim().ToEnglishNumber();

    public static string Create(string password)
    {
        var normalized = Normalize(password);
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Password is required.", nameof(password));
        return Prefix + Hasher.HashPassword(Context, normalized);
    }

    public static bool IsModern(string stored) =>
        stored?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Verify(string stored, string entered)
    {
        if (string.IsNullOrEmpty(stored) || string.IsNullOrWhiteSpace(entered) || entered.Length > 256)
            return false;

        var normalized = Normalize(entered);
        if (IsModern(stored))
        {
            try
            {
                return Hasher.VerifyHashedPassword(Context, stored[Prefix.Length..], normalized)
                    != PasswordVerificationResult.Failed;
            }
            catch (FormatException) { return false; }
            catch (ArgumentException) { return false; }
        }

        // هش قدیمی به صورت ASCII برگشت‌ناپذیر است؛ مقایسه در حافظه، نه با Collation دیتابیس.
        return LegacyEquals(stored, entered.GetHash()) ||
            (!string.Equals(entered, normalized, StringComparison.Ordinal) &&
             LegacyEquals(stored, normalized.GetHash()));
    }

    private static bool LegacyEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
