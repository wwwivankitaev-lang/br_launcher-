using System.Globalization;

namespace Bloodrusher.Application.Commerce;

public enum DemoOrderStatus { Created, Pending, Processing, Paid, Cancelled, Failed, Expired, Refunded }
public enum DemoPaymentOutcome { Succeed, Fail, Cancel, Expire }
public enum ProviderPaymentStatus { Pending, Paid, Failed, Cancelled, Expired }

/// <summary>Prices are stored as integer minor units (kopecks); the UI never supplies a price.</summary>
public sealed record StoreProduct(
    string Id,
    string Name,
    string Category,
    string Description,
    string ImageKey,
    long PriceMinorUnits,
    long DiscountMinorUnits,
    string CurrencyCode,
    bool IsAvailable,
    string? Duration,
    string? UsageNotice,
    long? BrAmount = null)
{
    public long AmountDueMinorUnits => checked(PriceMinorUnits - DiscountMinorUnits);
}

public static class StorePrice
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Format(long minorUnits, string currencyCode)
    {
        if (minorUnits < 0) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        var major = minorUnits / 100;
        var minor = minorUnits % 100;
        var amount = major.ToString("N0", Russian) + (minor == 0 ? "" : "," + minor.ToString("00", CultureInfo.InvariantCulture));
        return currencyCode == "RUB" ? amount + " ₽" : amount + " " + currencyCode;
    }
}

public sealed record PaymentMethodOption(string Id, string Name, string Description, string Icon, bool IsEnabled);

public sealed record DemoPaymentIntent(
    string Id,
    string OrderId,
    string PaymentMethodId,
    string Reference,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public sealed record DemoPaymentAttempt(
    string Id,
    string OrderId,
    string PaymentMethodId,
    string ProviderReference,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    ProviderPaymentStatus Status);

public sealed record DemoOrder(
    string Id,
    string UserId,
    string ProductId,
    string ProductName,
    string ProductCategory,
    string ImageKey,
    long AmountMinorUnits,
    string CurrencyCode,
    string? PaymentMethodId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset ExpiresAt,
    DemoOrderStatus Status,
    string? PaymentAttemptId,
    string? FailureReason,
    long? BrAmount = null,
    int? BrBalanceBefore = null);

public sealed record DemoPurchase(
    string Id,
    string OrderId,
    string ProductId,
    string ProductName,
    string ProductCategory,
    string ImageKey,
    long AmountMinorUnits,
    string CurrencyCode,
    DateTimeOffset PurchasedAt,
    string Status,
    long? BrAmount = null);

public sealed record DemoCommerceSnapshot
{
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public IReadOnlyList<DemoOrder> Orders { get; init; } = [];
    public IReadOnlyList<DemoPaymentAttempt> Attempts { get; init; } = [];
    public IReadOnlyList<DemoPurchase> Purchases { get; init; } = [];

    public DemoCommerceSnapshot Normalize()
    {
        if (SchemaVersion > CurrentSchemaVersion)
            throw new InvalidDataException("Данные заказов созданы более новой версией лаунчера.");
        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            Orders = (Orders ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.ProductId) && x.AmountMinorUnits >= 0 && x.CurrencyCode == "RUB").Take(1000).ToArray(),
            Attempts = (Attempts ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.OrderId)).Take(3000).ToArray(),
            Purchases = (Purchases ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.OrderId) && !string.IsNullOrWhiteSpace(x.ProductId)).Take(1000).ToArray()
        };
    }

    public static DemoCommerceSnapshot Default => new();
}

public sealed record CommerceResult<T>(bool Succeeded, string Message, T? Value)
{
    public static CommerceResult<T> Success(string message, T value) => new(true, message, value);
    public static CommerceResult<T> Failure(string message, T? value = default) => new(false, message, value);
}

public sealed record ProviderPaymentResult(ProviderPaymentStatus Status, string Message);

public interface IProductCatalog
{
    IReadOnlyList<StoreProduct> Products { get; }
    StoreProduct? Find(string productId);
}

public interface IDemoCommerceRepository
{
    DemoCommerceSnapshot Load();
    void Save(DemoCommerceSnapshot snapshot);
}

public interface IDemoPurchaseService
{
    DemoPurchase? CreateForPaidOrder(DemoOrder order, IReadOnlyList<DemoPurchase> existingPurchases, DateTimeOffset purchasedAt);
}

public interface IDemoOrderService
{
    DemoCommerceSnapshot Current { get; }
    CommerceResult<DemoOrder> CreateOrder(string productId);
    CommerceResult<DemoOrder> BeginPayment(string orderId, string paymentMethodId, DemoPaymentIntent intent);
    CommerceResult<DemoOrder> CompletePayment(string orderId, string paymentAttemptId, ProviderPaymentResult result);
    CommerceResult<DemoOrder> CancelOrder(string orderId);
    CommerceResult<DemoOrder> ExpireOrder(string orderId);
}

public interface IPaymentProvider
{
    IReadOnlyList<PaymentMethodOption> Methods { get; }
    Task<DemoPaymentIntent> CreateIntentAsync(DemoOrder order, string paymentMethodId, CancellationToken cancellationToken);
    Task<ProviderPaymentResult> GetStatusAsync(string paymentIntentId, CancellationToken cancellationToken);
    Task CancelAsync(string paymentIntentId, CancellationToken cancellationToken);
}

public interface IDemoPaymentScenarioProvider
{
    Task SimulateAsync(string paymentIntentId, DemoPaymentOutcome outcome, CancellationToken cancellationToken);
}

public interface IDemoCheckoutService
{
    IReadOnlyList<StoreProduct> Products { get; }
    IReadOnlyList<PaymentMethodOption> PaymentMethods { get; }
    IReadOnlyList<DemoOrder> Orders { get; }
    IReadOnlyList<DemoPurchase> Purchases { get; }
    IReadOnlyList<DemoPaymentAttempt> Attempts { get; }
    int BrBalance { get; }
    StoreProduct? FindProduct(string productId);
    DemoOrder? FindOrder(string orderId);
    bool IsPurchased(string productId);
    IReadOnlyList<DemoOrder> SearchOrders(DemoOrderStatus? status, string query);
    CommerceResult<DemoOrder> CreateOrder(string productId);
    Task<CommerceResult<DemoOrder>> BeginPaymentAsync(string orderId, string paymentMethodId, CancellationToken cancellationToken = default);
    Task<CommerceResult<DemoOrder>> SimulatePaymentAsync(string orderId, string paymentAttemptId, DemoPaymentOutcome outcome, CancellationToken cancellationToken = default);
    Task<CommerceResult<DemoOrder>> CheckPaymentStatusAsync(string orderId, CancellationToken cancellationToken = default);
    Task<CommerceResult<DemoOrder>> CancelAsync(string orderId, CancellationToken cancellationToken = default);
    Task<CommerceResult<DemoOrder>> RetryAsync(string orderId, string paymentMethodId, CancellationToken cancellationToken = default);
}
