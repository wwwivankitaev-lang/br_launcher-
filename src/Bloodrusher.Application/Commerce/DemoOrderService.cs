using Bloodrusher.Application.Common;
using Bloodrusher.Application.Demo;
namespace Bloodrusher.Application.Commerce;

/// <summary>Validates order transitions and atomically records successful purchases.</summary>
public sealed class DemoOrderService : IDemoOrderService
{
    private static readonly TimeSpan OrderLifetime = TimeSpan.FromMinutes(3);
    private readonly IDemoCommerceRepository repository;
    private readonly IProductCatalog catalog;
    private readonly TimeProvider timeProvider;
    private readonly IDemoPurchaseService purchaseService;
    private readonly IDemoLedgerService ledgerService;
    private readonly object gate = new();
    private DemoCommerceSnapshot state;

    public DemoOrderService(IDemoCommerceRepository repository, IProductCatalog catalog, IDemoPurchaseService purchaseService, IDemoLedgerService ledgerService, TimeProvider timeProvider)
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        this.ledgerService = ledgerService ?? throw new ArgumentNullException(nameof(ledgerService));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        try { state = repository.Load().Normalize(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            state = DemoCommerceSnapshot.Default;
            PersistenceError = ex.Message;
        }

        // The local demo provider has no remote intent to resume after restart.
        // Resolve its orphaned attempts immediately so users can safely retry.
        var interrupted = state.Orders.Where(x => x.Status is DemoOrderStatus.Pending or DemoOrderStatus.Processing).ToArray();
        if (interrupted.Length > 0)
        {
            var interruptedIds = interrupted.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
            var now = timeProvider.GetUtcNow();
            var recoveredOrders = state.Orders.Select(x => interruptedIds.Contains(x.Id)
                ? x with
                {
                    Status = x.ExpiresAt <= now ? DemoOrderStatus.Expired : DemoOrderStatus.Failed,
                    CompletedAt = now,
                    FailureReason = x.ExpiresAt <= now ? null : "Демо-сессия завершилась. Можно начать новую попытку."
                } : x).ToArray();
            var recoveredAttempts = state.Attempts.Select(x => interruptedIds.Contains(x.OrderId) &&
                x.Status == ProviderPaymentStatus.Pending
                ? x with { Status = x.ExpiresAt <= now ? ProviderPaymentStatus.Expired : ProviderPaymentStatus.Failed }
                : x).ToArray();
            var recovered = state with { Orders = recoveredOrders, Attempts = recoveredAttempts };
            try
            {
                repository.Save(recovered);
                state = recovered;
                PersistenceError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            {
                PersistenceError = ex.Message;
            }
        }
    }

    public string? PersistenceError { get; private set; }

    public DemoCommerceSnapshot Current
    {
        get
        {
            lock (gate) { ExpirePendingLocked(); return state; }
        }
    }

    public CommerceResult<DemoOrder> CreateOrder(string productId)
    {
        lock (gate)
        {
            ExpirePendingLocked();
            var product = catalog.Find(productId);
            if (product is null) return CommerceResult<DemoOrder>.Failure("Товар не найден.");
            if (!product.IsAvailable) return CommerceResult<DemoOrder>.Failure("Товар сейчас недоступен.");
            if (product.CurrencyCode != "RUB" || product.PriceMinorUnits <= 0 ||
                product.DiscountMinorUnits < 0 || product.DiscountMinorUnits > product.PriceMinorUnits ||
                product.BrAmount is <= 0 or > 1_000_000)
                return CommerceResult<DemoOrder>.Failure("Каталог содержит некорректную цену.");
            var purchased = state.Purchases.FirstOrDefault(x => x.ProductId == product.Id);
            if (product.BrAmount is null && purchased is not null)
                return CommerceResult<DemoOrder>.Failure("Этот товар уже приобретён.", state.Orders.FirstOrDefault(x => x.Id == purchased.OrderId));
            var now = timeProvider.GetUtcNow();
            var order = new DemoOrder("BR-" + now.ToString("yyyyMMdd") + "-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
                "demo-player", product.Id, product.Name, product.Category, product.ImageKey,
                product.AmountDueMinorUnits, product.CurrencyCode, null, now, null, now + OrderLifetime,
                DemoOrderStatus.Created, null, null, product.BrAmount,
                product.BrAmount is null ? null : ledgerService.Current.Balance);
            return Commit(state with { Orders = new[] { order }.Concat(state.Orders).Take(1000).ToArray() },
                "Заказ создан.", order);
        }
    }

    public CommerceResult<DemoOrder> BeginPayment(string orderId, string paymentMethodId, DemoPaymentIntent intent)
    {
        lock (gate)
        {
            ExpirePendingLocked();
            var order = state.Orders.FirstOrDefault(x => x.Id == orderId);
            if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
            if (order.Status == DemoOrderStatus.Paid) return CommerceResult<DemoOrder>.Failure("Заказ уже оплачен.", order);
            if (order.Status is not (DemoOrderStatus.Created or DemoOrderStatus.Failed or DemoOrderStatus.Cancelled or DemoOrderStatus.Expired))
                return CommerceResult<DemoOrder>.Failure("Для этого заказа нельзя начать новую попытку оплаты.", order);
            if (intent.OrderId != order.Id || intent.PaymentMethodId != paymentMethodId || string.IsNullOrWhiteSpace(intent.Id))
                return CommerceResult<DemoOrder>.Failure("Платёжная попытка не соответствует заказу.", order);
            var attempt = new DemoPaymentAttempt(intent.Id, order.Id, paymentMethodId, intent.Reference,
                intent.CreatedAt, intent.ExpiresAt, ProviderPaymentStatus.Pending);
            var updated = order with
            {
                Status = DemoOrderStatus.Pending,
                PaymentMethodId = paymentMethodId,
                PaymentAttemptId = attempt.Id,
                ExpiresAt = intent.ExpiresAt,
                CompletedAt = null,
                FailureReason = null
            };
            var attempts = state.Attempts.Where(x => x.Id != attempt.Id).Prepend(attempt).Take(3000).ToArray();
            return Commit(state with
            {
                Orders = ReplaceOrder(updated),
                Attempts = attempts
            }, "Ожидается демонстрационная оплата.", updated);
        }
    }

    public CommerceResult<DemoOrder> CompletePayment(string orderId, string paymentAttemptId, ProviderPaymentResult result)
    {
        lock (gate)
        {
            var order = state.Orders.FirstOrDefault(x => x.Id == orderId);
            if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
            if (order.Status == DemoOrderStatus.Paid && order.PaymentAttemptId == paymentAttemptId)
                return CommerceResult<DemoOrder>.Success("Заказ уже обработан.", order);
            if (order.Status != DemoOrderStatus.Pending || order.PaymentAttemptId != paymentAttemptId)
                return CommerceResult<DemoOrder>.Failure("Платёжная попытка устарела или уже обработана.", order);
            var attemptIndex = state.Attempts.ToList().FindIndex(x => x.Id == paymentAttemptId && x.OrderId == order.Id);
            if (attemptIndex < 0) return CommerceResult<DemoOrder>.Failure("Платёжная попытка не найдена.", order);
            var completedAt = timeProvider.GetUtcNow();
            var status = result.Status switch
            {
                ProviderPaymentStatus.Paid => DemoOrderStatus.Paid,
                ProviderPaymentStatus.Cancelled => DemoOrderStatus.Cancelled,
                ProviderPaymentStatus.Expired => DemoOrderStatus.Expired,
                ProviderPaymentStatus.Failed => DemoOrderStatus.Failed,
                _ => DemoOrderStatus.Pending
            };
            if (status == DemoOrderStatus.Pending)
                return CommerceResult<DemoOrder>.Failure("Платёжный провайдер не завершил попытку.", order);
            var updated = order with
            {
                Status = status,
                CompletedAt = completedAt,
                FailureReason = status == DemoOrderStatus.Failed ? result.Message : null
            };
            var attempts = state.Attempts.ToArray();
            attempts[attemptIndex] = attempts[attemptIndex] with { Status = result.Status };
            var purchases = state.Purchases;
            if (status == DemoOrderStatus.Paid)
            {
                if (updated.BrAmount is > 0)
                {
                    var credit = ledgerService.CreditPurchasedBr(updated.Id, checked((int)updated.BrAmount.Value));
                    if (!credit.Succeeded)
                        return CommerceResult<DemoOrder>.Failure("Заказ оплачен в демо-провайдере, но начисление BR не сохранено: " + credit.Message, order);
                }
                var purchase = purchaseService.CreateForPaidOrder(updated, purchases, completedAt);
                if (purchase is not null)
                    purchases = new[] { purchase }.Concat(purchases).Take(1000).ToArray();
            }
            return Commit(state with { Orders = ReplaceOrder(updated), Attempts = attempts, Purchases = purchases },
                status == DemoOrderStatus.Paid ? "Демонстрационная оплата завершена." : result.Message, updated);
        }
    }

    public CommerceResult<DemoOrder> CancelOrder(string orderId)
    {
        lock (gate)
        {
            var order = state.Orders.FirstOrDefault(x => x.Id == orderId);
            if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
            if (order.Status == DemoOrderStatus.Cancelled) return CommerceResult<DemoOrder>.Success("Заказ уже отменён.", order);
            if (order.Status is not (DemoOrderStatus.Created or DemoOrderStatus.Pending))
                return CommerceResult<DemoOrder>.Failure("Текущий статус заказа нельзя отменить.", order);
            var updated = order with { Status = DemoOrderStatus.Cancelled, CompletedAt = timeProvider.GetUtcNow() };
            var attempts = state.Attempts.Select(x => x.Id == order.PaymentAttemptId
                ? x with { Status = ProviderPaymentStatus.Cancelled } : x).ToArray();
            return Commit(state with { Orders = ReplaceOrder(updated), Attempts = attempts }, "Заказ отменён.", updated);
        }
    }

    public CommerceResult<DemoOrder> ExpireOrder(string orderId)
    {
        lock (gate)
        {
            var order = state.Orders.FirstOrDefault(x => x.Id == orderId);
            if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
            if (order.Status == DemoOrderStatus.Expired) return CommerceResult<DemoOrder>.Success("Время оплаты истекло.", order);
            if (order.Status != DemoOrderStatus.Pending)
                return CommerceResult<DemoOrder>.Failure("Только ожидающий заказ можно завершить по таймауту.", order);
            var updated = order with { Status = DemoOrderStatus.Expired, CompletedAt = timeProvider.GetUtcNow() };
            var attempts = state.Attempts.Select(x => x.Id == order.PaymentAttemptId
                ? x with { Status = ProviderPaymentStatus.Expired } : x).ToArray();
            return Commit(state with { Orders = ReplaceOrder(updated), Attempts = attempts }, "Время оплаты истекло.", updated);
        }
    }

    private IReadOnlyList<DemoOrder> ReplaceOrder(DemoOrder updated)
        => state.Orders.Select(x => x.Id == updated.Id ? updated : x).ToArray();

    private CommerceResult<DemoOrder> Commit(DemoCommerceSnapshot next, string message, DemoOrder order)
    {
        try
        {
            next = next.Normalize();
            repository.Save(next);
            state = next;
            PersistenceError = null;
            return CommerceResult<DemoOrder>.Success(message, order);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            PersistenceError = ex.Message;
            return CommerceResult<DemoOrder>.Failure("Не удалось сохранить заказ. Изменения отменены.", null);
        }
    }

    private void ExpirePendingLocked()
    {
        var now = timeProvider.GetUtcNow();
        var expiredOrders = state.Orders.Where(x => x.Status == DemoOrderStatus.Pending && x.ExpiresAt <= now).ToArray();
        if (expiredOrders.Length == 0) return;
        var ids = expiredOrders.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var orders = state.Orders.Select(x => ids.Contains(x.Id)
            ? x with { Status = DemoOrderStatus.Expired, CompletedAt = now } : x).ToArray();
        var attempts = state.Attempts.Select(x => ids.Contains(x.OrderId) && x.Status == ProviderPaymentStatus.Pending
            ? x with { Status = ProviderPaymentStatus.Expired } : x).ToArray();
        try { var next = state with { Orders = orders, Attempts = attempts }; repository.Save(next); state = next; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { PersistenceError = ex.Message; }
    }
}
