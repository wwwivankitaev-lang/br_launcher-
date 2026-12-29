namespace Bloodrusher.Application.Commerce;

public sealed record DemoPaymentConfiguration
{
    public bool SbpEnabled { get; init; } = true;
    public bool CardEnabled { get; init; } = true;
}

/// <summary>Local scenario provider. It does not create bank intents or transmit payment data.</summary>
public sealed class DemoPaymentProvider : IPaymentProvider, IDemoPaymentScenarioProvider
{
    private readonly TimeProvider timeProvider;
    private readonly IReadOnlyDictionary<string, PaymentMethodOption> methods;
    private readonly Dictionary<string, ProviderPaymentResult> attempts = new(StringComparer.Ordinal);
    private readonly object gate = new();

    public DemoPaymentProvider(TimeProvider timeProvider, DemoPaymentConfiguration configuration)
    {
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        ArgumentNullException.ThrowIfNull(configuration);
        // Only SBP is exposed to the launcher UI. Keep the legacy card
        // scenario internally so existing lifecycle tests can exercise failures.
        Methods = new[]
        {
            new PaymentMethodOption("sbp", "СБП", "Демонстрационный QR-код без платёжных реквизитов.", "▦", configuration.SbpEnabled)
        };
        methods = new[]
        {
            new PaymentMethodOption("sbp", "СБП", "Демонстрационный QR-код без платёжных реквизитов.", "▦", configuration.SbpEnabled),
            new PaymentMethodOption("card", "Тестовый сценарий карты", "Внутренний сценарий тестирования, не отображается пользователю.", "▭", configuration.CardEnabled)
        }.ToDictionary(x => x.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<PaymentMethodOption> Methods { get; }

    public Task<DemoPaymentIntent> CreateIntentAsync(DemoOrder order, string paymentMethodId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(order);
        if (!methods.TryGetValue(paymentMethodId, out var method) || !method.IsEnabled)
            throw new InvalidOperationException("Этот демонстрационный способ оплаты недоступен.");
        var now = timeProvider.GetUtcNow();
        var id = Guid.NewGuid().ToString("N");
        var intent = new DemoPaymentIntent(id, order.Id, paymentMethodId, "DEMO-" + order.Id,
            now, now.AddMinutes(3));
        lock (gate) attempts[id] = new ProviderPaymentResult(ProviderPaymentStatus.Pending, "Ожидается выбор демонстрационного сценария.");
        return Task.FromResult(intent);
    }

    public Task<ProviderPaymentResult> GetStatusAsync(string paymentIntentId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
            return Task.FromResult(attempts.TryGetValue(paymentIntentId, out var status)
                ? status
                : new ProviderPaymentResult(ProviderPaymentStatus.Failed, "Демо-платёжная попытка не найдена."));
    }

    public Task CancelAsync(string paymentIntentId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (attempts.TryGetValue(paymentIntentId, out var status) && status.Status == ProviderPaymentStatus.Pending)
                attempts[paymentIntentId] = new ProviderPaymentResult(ProviderPaymentStatus.Cancelled, "Демо-заказ отменён.");
        }
        return Task.CompletedTask;
    }

    public Task SimulateAsync(string paymentIntentId, DemoPaymentOutcome outcome, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!attempts.TryGetValue(paymentIntentId, out var status))
                throw new InvalidOperationException("Демо-платёжная попытка не найдена.");
            if (status.Status != ProviderPaymentStatus.Pending)
                return Task.CompletedTask;
            attempts[paymentIntentId] = outcome switch
            {
                DemoPaymentOutcome.Succeed => new(ProviderPaymentStatus.Paid, "Демо-оплата успешна."),
                DemoPaymentOutcome.Fail => new(ProviderPaymentStatus.Failed, "Демо-сценарий: платёж отклонён."),
                DemoPaymentOutcome.Cancel => new(ProviderPaymentStatus.Cancelled, "Оплата отменена пользователем."),
                DemoPaymentOutcome.Expire => new(ProviderPaymentStatus.Expired, "Время оплаты истекло."),
                _ => new(ProviderPaymentStatus.Failed, "Неизвестный демонстрационный сценарий.")
            };
        }
        return Task.CompletedTask;
    }
}
