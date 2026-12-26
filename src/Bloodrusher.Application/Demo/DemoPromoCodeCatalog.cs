namespace Bloodrusher.Application.Demo;

public sealed record DemoPromoCode(string Code, int BrReward, DateTimeOffset ExpiresAtUtc);

/// <summary>Local demo promotions with explicit expiry timestamps and BR rewards.</summary>
public static class DemoPromoCodeCatalog
{
    private static readonly IReadOnlyList<DemoPromoCode> codes =
    [
        new("BRWELCOME", 250, new DateTimeOffset(2027, 12, 31, 23, 59, 59, TimeSpan.Zero)),
        new("BLOOD100", 100, new DateTimeOffset(2027, 06, 30, 23, 59, 59, TimeSpan.Zero)),
        new("WINTER500", 500, new DateTimeOffset(2027, 01, 31, 23, 59, 59, TimeSpan.Zero)),
        new("OLDBLOOD", 75, new DateTimeOffset(2025, 12, 31, 23, 59, 59, TimeSpan.Zero))
    ];

    public static IReadOnlyList<DemoPromoCode> Codes => codes;

    public static DemoPromoCode? Find(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        return codes.FirstOrDefault(x => string.Equals(x.Code, normalized, StringComparison.Ordinal));
    }
}
