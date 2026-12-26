using System.Globalization;
using System.Text.RegularExpressions;

namespace Bloodrusher.Application.Commerce;

/// <summary>Local-only checks for deliberately fictional demo card values.</summary>
public static partial class DemoCardValidator
{
    private const string DemoPrefix = "9999";

    public static bool IsValidCardNumber(string? value)
    {
        var digits = Digits(value);
        if (digits.Length != 16 || !digits.StartsWith(DemoPrefix, StringComparison.Ordinal))
            return false;

        var sum = 0;
        var doubleDigit = false;
        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var digit = digits[index] - '0';
            if (doubleDigit && (digit *= 2) > 9)
                digit -= 9;
            sum += digit;
            doubleDigit = !doubleDigit;
        }
        return sum % 10 == 0;
    }

    public static bool IsValidCardholderName(string? value)
        => !string.IsNullOrWhiteSpace(value) && CardholderNameRegex().IsMatch(value.Trim());

    public static bool IsValidExpiry(string? value, DateTimeOffset? now = null)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (normalized.Length != 5 || normalized[2] != '/' ||
            !int.TryParse(normalized.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(normalized.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var shortYear) ||
            month is < 1 or > 12)
            return false;

        var year = 2000 + shortYear;
        var today = now ?? DateTimeOffset.UtcNow;
        return year > today.Year || year == today.Year && month >= today.Month;
    }

    public static bool IsValidCvv(string? value)
        => value is { Length: 3 or 4 } && value.All(char.IsAsciiDigit);

    public static string Digits(string? value)
        => new((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    [GeneratedRegex(@"^[A-Z]{2,}(?: [A-Z]{2,})+$", RegexOptions.CultureInvariant)]
    private static partial Regex CardholderNameRegex();
}
