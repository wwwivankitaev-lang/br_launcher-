namespace Bloodrusher.Application.Demo;

public sealed record DemoTransaction(string Id, string Kind, string Description, int Amount, DateTimeOffset CreatedAt);

public sealed record DemoLedger
{
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public int Balance { get; init; } = 500;
    public bool BattlePassOwned { get; init; }
    public IReadOnlyList<DemoTransaction> Transactions { get; init; } = [];
    public IReadOnlyList<string> UsedPromoCodes { get; init; } = [];

    public DemoLedger Normalize()
    {
        if (SchemaVersion > CurrentSchemaVersion)
            throw new InvalidDataException("Файл демонстрационных данных создан более новой версией лаунчера.");
        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            Balance = Math.Clamp(Balance, 0, 1_000_000_000),
            Transactions = (Transactions ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.Kind) && !string.IsNullOrWhiteSpace(x.Description)).Take(500).ToArray(),
            UsedPromoCodes = (UsedPromoCodes ?? []).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).Take(100).ToArray()
        };
    }

    public static DemoLedger Default => new();
}

public sealed record DemoOperationResult(bool Succeeded, string Message, DemoLedger State)
{
    public static DemoOperationResult Success(string message, DemoLedger state) => new(true, message, state);
    public static DemoOperationResult Failure(string message, DemoLedger state) => new(false, message, state);
}

public interface IDemoLedgerRepository
{
    DemoLedger Load();
    void Save(DemoLedger ledger);
}

public interface IDemoLedgerService
{
    DemoLedger Current { get; }
    DemoOperationResult TopUp(int amount);
    DemoOperationResult Purchase(string productId, string productName, int price);
    DemoOperationResult BuyCoinPack(string productId, int coins, int price);
    DemoOperationResult ApplyPromoCode(string code);
    DemoOperationResult PurchaseBattlePass(int price);
}

public sealed class DemoLedgerService : IDemoLedgerService
{
    private readonly IDemoLedgerRepository repository;
    private readonly TimeProvider timeProvider;
    private readonly object gate = new();
    private DemoLedger current;

    public DemoLedgerService(IDemoLedgerRepository repository, TimeProvider timeProvider)
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        try { current = repository.Load().Normalize(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            current = DemoLedger.Default;
            PersistenceError = ex.Message;
        }
    }

    public string? PersistenceError { get; private set; }
    public DemoLedger Current { get { lock (gate) return current; } }

    public DemoOperationResult TopUp(int amount)
    {
        lock (gate)
        {
            if (amount is < 1 or > 1_000_000) return DemoOperationResult.Failure("Сумма должна быть от 1 до 1 000 000 BR.", current);
            if ((long)current.Balance + amount > 1_000_000_000) return DemoOperationResult.Failure("Достигнут лимит баланса.", current);
            return Commit(current with { Balance = current.Balance + amount,
                Transactions = Add(current, "Пополнение", "Демо-пополнение баланса", amount) }, $"Баланс пополнен на {amount} BR.");
        }
    }

    public DemoOperationResult Purchase(string productId, string productName, int price)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(productId) || string.IsNullOrWhiteSpace(productName) || price <= 0)
                return DemoOperationResult.Failure("Не удалось проверить товар.", current);
            if (current.Transactions.Any(x => x.Kind == "Покупка" && x.Id == "purchase:" + productId))
                return DemoOperationResult.Failure("Этот товар уже куплен.", current);
            if (current.Balance < price) return DemoOperationResult.Failure($"Недостаточно BR. Нужно {price}, доступно {current.Balance}.", current);
            var tx = new DemoTransaction("purchase:" + productId, "Покупка", productName, -price, timeProvider.GetUtcNow());
            return Commit(current with { Balance = current.Balance - price, Transactions = Prepend(current, tx) }, $"Покупка «{productName}» выполнена.");
        }
    }

    public DemoOperationResult BuyCoinPack(string productId, int coins, int price)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(productId) || coins <= 0 || price <= 0)
                return DemoOperationResult.Failure("Некорректный пакет BR.", current);
            if (current.Transactions.Any(x => x.Kind == "Покупка BR" && x.Id == "coin-pack:" + productId))
                return DemoOperationResult.Failure("Этот пакет уже куплен.", current);
            if (current.Balance < price)
                return DemoOperationResult.Failure($"Недостаточно BR. Нужно {price}, доступно {current.Balance}.", current);
            if ((long)current.Balance - price + coins > 1_000_000_000)
                return DemoOperationResult.Failure("Достигнут лимит демонстрационного баланса.", current);
            var debit = new DemoTransaction("coin-pack:" + productId, "Покупка BR", $"Пакет {coins:N0} BR", -price, timeProvider.GetUtcNow());
            var credit = new DemoTransaction(Guid.NewGuid().ToString("N"), "Начисление BR", "Демо-пакет валюты", coins, timeProvider.GetUtcNow());
            return Commit(current with
            {
                Balance = current.Balance - price + coins,
                Transactions = new[] { debit, credit }.Concat(current.Transactions).Take(500).ToArray()
            }, $"Пакет начислен: +{coins:N0} BR за {price:N0} BR.");
        }
    }

    public DemoOperationResult PurchaseBattlePass(int price)
    {
        lock (gate)
        {
            if (price <= 0) return DemoOperationResult.Failure("Некорректная цена пропуска.", current);
            if (current.BattlePassOwned) return DemoOperationResult.Failure("Боевой пропуск уже активирован.", current);
            if (current.Balance < price) return DemoOperationResult.Failure($"Недостаточно BR. Нужно {price}, доступно {current.Balance}.", current);
            return Commit(current with { BattlePassOwned = true, Balance = current.Balance - price,
                Transactions = Add(current, "Покупка", "Боевой пропуск", -price) }, "Боевой пропуск активирован.");
        }
    }

    public DemoOperationResult ApplyPromoCode(string code)
    {
        lock (gate)
        {
            var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (normalized.Length is < 3 or > 32) return DemoOperationResult.Failure("Введите корректный промокод.", current);
            if (current.UsedPromoCodes.Contains(normalized, StringComparer.Ordinal)) return DemoOperationResult.Failure("Этот промокод уже использован.", current);
            var amount = normalized switch { "BRWELCOME" => 250, "BLOOD100" => 100, _ => 0 };
            if (amount == 0) return DemoOperationResult.Failure("Промокод не найден.", current);
            return Commit(current with { Balance = current.Balance + amount, UsedPromoCodes = current.UsedPromoCodes.Append(normalized).ToArray(),
                Transactions = Add(current, "Промокод", normalized, amount) }, $"Промокод применён: +{amount} BR.");
        }
    }

    private DemoOperationResult Commit(DemoLedger next, string message)
    {
        try { next = next.Normalize(); repository.Save(next); current = next; PersistenceError = null; return DemoOperationResult.Success(message, current); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { PersistenceError = ex.Message; return DemoOperationResult.Failure("Не удалось сохранить данные. Изменения отменены.", current); }
    }

    private IReadOnlyList<DemoTransaction> Add(DemoLedger state, string kind, string description, int amount)
        => Prepend(state, new DemoTransaction(Guid.NewGuid().ToString("N"), kind, description, amount, timeProvider.GetUtcNow()));
    private static IReadOnlyList<DemoTransaction> Prepend(DemoLedger state, DemoTransaction tx)
        => new[] { tx }.Concat(state.Transactions).Take(500).ToArray();
}
