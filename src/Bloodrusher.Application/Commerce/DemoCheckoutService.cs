using Bloodrusher.Application.Demo;
namespace Bloodrusher.Application.Commerce;

/// <summary>Checkout orchestration kept independent of any concrete payment provider.</summary>
public sealed class DemoCheckoutService : IDemoCheckoutService
{
    private readonly IProductCatalog catalog;
    private readonly IDemoOrderService orders;
    private readonly IDemoLedgerService ledger;
    private readonly IPaymentProvider paymentProvider;
    private readonly IDemoPaymentScenarioProvider? demoScenarioProvider;

    public DemoCheckoutService(IProductCatalog catalog, IDemoOrderService orders, IPaymentProvider paymentProvider, IDemoLedgerService ledger)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.orders = orders ?? throw new ArgumentNullException(nameof(orders));
        this.paymentProvider = paymentProvider ?? throw new ArgumentNullException(nameof(paymentProvider));
        this.ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        demoScenarioProvider = paymentProvider as IDemoPaymentScenarioProvider;
    }

    public IReadOnlyList<StoreProduct> Products => catalog.Products;
    public IReadOnlyList<PaymentMethodOption> PaymentMethods => paymentProvider.Methods;
    public IReadOnlyList<DemoOrder> Orders => orders.Current.Orders;
    public IReadOnlyList<DemoPurchase> Purchases => orders.Current.Purchases;
    public IReadOnlyList<DemoPaymentAttempt> Attempts => orders.Current.Attempts;
    public int BrBalance => ledger.Current.Balance;
    public StoreProduct? FindProduct(string productId) => catalog.Find(productId);
    public DemoOrder? FindOrder(string orderId) => orders.Current.Orders.FirstOrDefault(x => x.Id == orderId);
    public bool IsPurchased(string productId)
        => catalog.Find(productId)?.BrAmount is null && orders.Current.Purchases.Any(x => x.ProductId == productId);

    public IReadOnlyList<DemoOrder> SearchOrders(DemoOrderStatus? status, string query)
    {
        var normalized = (query ?? string.Empty).Trim();
        return orders.Current.Orders
            .Where(x => status is null || x.Status == status.Value)
            .Where(x => normalized.Length == 0 || x.Id.Contains(normalized, StringComparison.OrdinalIgnoreCase) ||
                x.ProductName.Contains(normalized, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.CreatedAt)
            .ToArray();
    }

    public CommerceResult<DemoOrder> CreateOrder(string productId)
        => orders.CreateOrder(productId);

    public async Task<CommerceResult<DemoOrder>> BeginPaymentAsync(
        string orderId, string paymentMethodId, CancellationToken cancellationToken = default)
    {
        var order = FindOrder(orderId);
        if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
        var method = paymentProvider.Methods.FirstOrDefault(x => x.Id == paymentMethodId && x.IsEnabled);
        if (method is null) return CommerceResult<DemoOrder>.Failure("Выберите доступный способ оплаты.", order);
        try
        {
            var intent = await paymentProvider.CreateIntentAsync(order, paymentMethodId, cancellationToken);
            var result = orders.BeginPayment(orderId, paymentMethodId, intent);
            if (!result.Succeeded)
                await paymentProvider.CancelAsync(intent.Id, cancellationToken);
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        { return CommerceResult<DemoOrder>.Failure(ex.Message, order); }
    }

    public async Task<CommerceResult<DemoOrder>> SimulatePaymentAsync(
        string orderId, string paymentAttemptId, DemoPaymentOutcome outcome, CancellationToken cancellationToken = default)
    {
        var order = FindOrder(orderId);
        if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
        if (order.Status == DemoOrderStatus.Paid && order.PaymentAttemptId == paymentAttemptId)
            return CommerceResult<DemoOrder>.Success("Заказ уже оплачен.", order);
        if (order.Status != DemoOrderStatus.Pending || order.PaymentAttemptId != paymentAttemptId)
            return CommerceResult<DemoOrder>.Failure("Эта попытка оплаты уже завершена или устарела.", order);
        if (demoScenarioProvider is null)
            return CommerceResult<DemoOrder>.Failure("Демо-сценарии недоступны для выбранного провайдера.", order);
        try
        {
            await demoScenarioProvider.SimulateAsync(paymentAttemptId, outcome, cancellationToken);
            var paymentResult = await paymentProvider.GetStatusAsync(paymentAttemptId, cancellationToken);
            return orders.CompletePayment(orderId, paymentAttemptId, paymentResult);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        { return CommerceResult<DemoOrder>.Failure(ex.Message, order); }
    }

    public async Task<CommerceResult<DemoOrder>> CheckPaymentStatusAsync(
        string orderId, CancellationToken cancellationToken = default)
    {
        var order = FindOrder(orderId);
        if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
        if (order.Status != DemoOrderStatus.Pending || order.PaymentAttemptId is null)
            return CommerceResult<DemoOrder>.Failure("Заказ сейчас не ожидает оплату.", order);
        try
        {
            var paymentResult = await paymentProvider.GetStatusAsync(order.PaymentAttemptId, cancellationToken);
            if (paymentResult.Status == ProviderPaymentStatus.Pending)
                return CommerceResult<DemoOrder>.Success("Оплата пока не подтверждена.", order);
            return orders.CompletePayment(order.Id, order.PaymentAttemptId, paymentResult);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        { return CommerceResult<DemoOrder>.Failure(ex.Message, order); }
    }

    public async Task<CommerceResult<DemoOrder>> CancelAsync(string orderId, CancellationToken cancellationToken = default)
    {
        var order = FindOrder(orderId);
        if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
        if (order.PaymentAttemptId is not null)
        {
            try { await paymentProvider.CancelAsync(order.PaymentAttemptId, cancellationToken); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            { return CommerceResult<DemoOrder>.Failure(ex.Message, order); }
        }
        return orders.CancelOrder(orderId);
    }

    public async Task<CommerceResult<DemoOrder>> RetryAsync(
        string orderId, string paymentMethodId, CancellationToken cancellationToken = default)
    {
        var order = FindOrder(orderId);
        if (order is null) return CommerceResult<DemoOrder>.Failure("Заказ не найден.");
        if (order.Status is not (DemoOrderStatus.Failed or DemoOrderStatus.Cancelled or DemoOrderStatus.Expired))
            return CommerceResult<DemoOrder>.Failure("Повторная попытка для этого статуса недоступна.", order);
        return await BeginPaymentAsync(orderId, paymentMethodId, cancellationToken);
    }
}
