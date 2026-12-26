namespace Bloodrusher.Application.Demo;

public sealed record DemoTransaction(string Id, string Kind, string Description, int Amount, DateTimeOffset CreatedAt);

public sealed record DemoNotification(string Id, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);
public sealed record DemoPromoActivation(string Id, string Code, int BrReward, DateTimeOffset ActivatedAt, DateTimeOffset ExpiresAtUtc);

public sealed record DemoSupportAttachment(string FileName, string RelativePath, long Length, string MediaType);

public sealed record DemoSupportTechnicalInfo(
    string LauncherVersion,
    string BuildType,
    string WindowsVersion,
    string ScreenResolution,
    string Theme,
    DateTimeOffset CapturedAt);

public sealed record DemoSupportTicket(string Id, string Category, string Description, string? AttachmentName, string Status, DateTimeOffset CreatedAt)
{
    public string Title { get; init; } = "Обращение";
    public IReadOnlyList<string> ReproductionSteps { get; init; } = [];
    public string ExpectedResult { get; init; } = "";
    public string ActualResult { get; init; } = "";
    public string Frequency { get; init; } = "";
    public string Impact { get; init; } = "";
    public IReadOnlyList<DemoSupportAttachment> Attachments { get; init; } = [];
    public DemoSupportTechnicalInfo? TechnicalInfo { get; init; }
}

public sealed record DemoSupportTicketDraft(
    string Title,
    string Category,
    string Description,
    IReadOnlyList<string> ReproductionSteps,
    string ExpectedResult,
    string ActualResult,
    string Frequency,
    string Impact,
    DemoSupportTechnicalInfo TechnicalInfo)
{
    public static IReadOnlyList<string> SupportedCategories { get; } =
    [
        "Интерфейс и дизайн",
        "Кнопки и взаимодействия",
        "Профиль и персонажи",
        "Скины и 3D-просмотр",
        "Магазин и покупки",
        "Аккаунт и безопасность",
        "Настройки",
        "Производительность и зависания",
        "Вылеты и запуск",
        "Другое",
        "Предложение"
    ];
}
public sealed record DemoSession(string Id, string Device, string Location, bool IsCurrent, DateTimeOffset LastActive);
public sealed record DemoActivityEvent(string Id, string Description, DateTimeOffset CreatedAt);

public sealed record DemoAccount
{
    public string Email { get; init; } = "player@bloodrusher.demo";
    public string Phone { get; init; } = "+7 900 000-00-00";
    public bool EmailVerified { get; init; } = true;
    public bool PhoneVerified { get; init; }
    public bool TwoFactorEnabled { get; init; }
    public DateTimeOffset? PasswordChangedAt { get; init; }
    public string? PendingEmail { get; init; }
    public string? PendingPhone { get; init; }
    public IReadOnlyList<string> RecoveryCodes { get; init; } = [];
    public static DemoAccount Default => new();
}

public sealed record DemoLedger
{
    public const int CurrentSchemaVersion = 3;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public int Balance { get; init; } = 500;
    public bool BattlePassOwned { get; init; }
    public DemoAccount Account { get; init; } = DemoAccount.Default;
    public IReadOnlyList<DemoNotification> Notifications { get; init; } = [];
    public IReadOnlyList<DemoSupportTicket> SupportTickets { get; init; } = [];
    public IReadOnlyList<DemoSession> Sessions { get; init; } = [];
    public IReadOnlyList<DemoActivityEvent> Activity { get; init; } = [];
    public IReadOnlyList<DemoTransaction> Transactions { get; init; } = [];
    public IReadOnlyList<string> UsedPromoCodes { get; init; } = [];
    public IReadOnlyList<DemoPromoActivation> PromoActivations { get; init; } = [];

    public DemoLedger Normalize()
    {
        if (SchemaVersion > CurrentSchemaVersion)
            throw new InvalidDataException("Файл демонстрационных данных создан более новой версией лаунчера.");
        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            Account = (Account ?? DemoAccount.Default) with
            {
                Email = Account?.Email?.Trim() is { Length: > 0 } email ? email : DemoAccount.Default.Email,
                Phone = Account?.Phone?.Trim() is { Length: > 0 } phone ? phone : DemoAccount.Default.Phone,
                RecoveryCodes = (Account?.RecoveryCodes ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Take(20).ToArray()
            },
            Balance = Math.Clamp(Balance, 0, 1_000_000_000),
            Notifications = (Notifications ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Title) && !string.IsNullOrWhiteSpace(x.Body)).Take(200).ToArray(),
            Sessions = (Sessions ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Device)).Take(20).ToArray(),
            Activity = (Activity ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Description)).Take(500).ToArray(),
            Transactions = (Transactions ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.Kind) && !string.IsNullOrWhiteSpace(x.Description)).Take(500).ToArray(),
            UsedPromoCodes = (UsedPromoCodes ?? []).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).Take(100).ToArray(),
            PromoActivations = (PromoActivations ?? []).Where(x => x is not null &&
                !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Code) && x.BrReward > 0)
                .Take(100).ToArray(),
            SupportTickets = (SupportTickets ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id) &&
                !string.IsNullOrWhiteSpace(x.Category) && !string.IsNullOrWhiteSpace(x.Description))
                .Select(x => x with
                {
                    Title = string.IsNullOrWhiteSpace(x.Title) ? "Обращение" : x.Title.Trim(),
                    ReproductionSteps = (x.ReproductionSteps ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Take(50).ToArray(),
                    Attachments = (x.Attachments ?? []).Where(a => a is not null &&
                        !string.IsNullOrWhiteSpace(a.FileName) && !string.IsNullOrWhiteSpace(a.RelativePath) && a.Length >= 0)
                        .Take(10).ToArray()
                }).Take(200).ToArray()
        };
    }

    public static DemoLedger Default => new()
    {
        Notifications =
        [
            new("welcome", "Добро пожаловать", "Данные лаунчера хранятся локально в демонстрационном режиме.", DateTimeOffset.UtcNow, false),
            new("season", "Новый сезон", "Боевой пропуск и награды доступны в магазине.", DateTimeOffset.UtcNow.AddMinutes(-20), false)
        ],
        Sessions =
        [
            new("current", "Это устройство", "Текущий сеанс", true, DateTimeOffset.UtcNow),
            new("demo-desktop", "Windows · Desktop", "Демо-устройство", false, DateTimeOffset.UtcNow.AddHours(-2))
        ]
    };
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

public interface IDemoSupportAttachmentRepository
{
    IReadOnlyList<DemoSupportAttachment> Save(string ticketId, IReadOnlyList<string> sourceFiles);
    void Delete(string ticketId);
}

public interface IDemoLedgerService
{
    DemoLedger Current { get; }
    DemoOperationResult TopUp(int amount);
    DemoOperationResult Purchase(string productId, string productName, int price);
    DemoOperationResult BuyCoinPack(string productId, int coins, int price);
    DemoOperationResult CreditPurchasedBr(string orderId, int amount);
    DemoOperationResult ApplyPromoCode(string code);
    DemoOperationResult CreateSupportTicket(DemoSupportTicketDraft draft, IReadOnlyList<string> attachmentSourcePaths);
    DemoOperationResult PurchaseBattlePass(int price);
    DemoOperationResult ChangePassword(string newPassword, string confirmation);
    DemoOperationResult BeginEmailChange(string email);
    DemoOperationResult ConfirmEmailChange(string code);
    DemoOperationResult BeginPhoneChange(string phone);
    DemoOperationResult ConfirmPhoneChange(string code);
    DemoOperationResult SetTwoFactor(bool enabled);
    DemoOperationResult MarkNotificationRead(string notificationId);
    DemoOperationResult MarkAllNotificationsRead();
    DemoOperationResult CreateSupportTicket(string category, string description, string? attachmentName);
    DemoOperationResult LogoutOtherSessions();
    DemoOperationResult RecordActivity(string description);
}

public sealed class DemoLedgerService : IDemoLedgerService
{
    private readonly IDemoLedgerRepository repository;
    private readonly TimeProvider timeProvider;
    private readonly IDemoSupportAttachmentRepository? attachmentRepository;
    private readonly object gate = new();
    private DemoLedger current;

    public DemoLedgerService(
        IDemoLedgerRepository repository,
        TimeProvider timeProvider,
        IDemoSupportAttachmentRepository? attachmentRepository = null)
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.attachmentRepository = attachmentRepository;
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

    /// <summary>
    /// Credits a BR package exactly once for a paid RUB order. The order id is
    /// persisted with the balance mutation so a retry after a partial checkout
    /// save cannot grant the same package twice.
    /// </summary>
    public DemoOperationResult CreditPurchasedBr(string orderId, int amount)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(orderId) || amount is < 1 or > 1_000_000)
                return DemoOperationResult.Failure("Некорректное начисление BR.", current);
            var transactionId = "coin-order:" + orderId;
            if (current.Transactions.Any(x => x.Id == transactionId))
                return DemoOperationResult.Success("BR по этому заказу уже начислены.", current);
            if ((long)current.Balance + amount > 1_000_000_000)
                return DemoOperationResult.Failure("Достигнут лимит демонстрационного баланса.", current);

            var transaction = new DemoTransaction(transactionId, "Покупка BR",
                $"Пополнение за рубли: +{amount:N0} BR", amount, timeProvider.GetUtcNow());
            return Commit(current with
            {
                Balance = current.Balance + amount,
                Transactions = Prepend(current, transaction)
            }, $"Начислено +{amount:N0} BR.");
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
            var promo = DemoPromoCodeCatalog.Find(normalized);
            if (promo is null) return DemoOperationResult.Failure("Промокод не найден.", current);
            var now = timeProvider.GetUtcNow();
            if (now > promo.ExpiresAtUtc)
                return DemoOperationResult.Failure("Срок действия промокода истёк.", current);
            if ((long)current.Balance + promo.BrReward > 1_000_000_000)
                return DemoOperationResult.Failure("Достигнут лимит демонстрационного баланса.", current);
            var activation = new DemoPromoActivation(Guid.NewGuid().ToString("N"), promo.Code,
                promo.BrReward, now, promo.ExpiresAtUtc);
            return Commit(current with
            {
                Balance = current.Balance + promo.BrReward,
                UsedPromoCodes = current.UsedPromoCodes.Append(promo.Code).ToArray(),
                PromoActivations = new[] { activation }.Concat(current.PromoActivations).Take(100).ToArray(),
                Transactions = Add(current, "Промокод", promo.Code, promo.BrReward)
            }, $"Промокод применён: +{promo.BrReward:N0} BR.");
        }
    }

    public DemoOperationResult ChangePassword(string newPassword, string confirmation)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
                return DemoOperationResult.Failure("Пароль должен содержать не менее 8 символов.", current);
            if (!string.Equals(newPassword, confirmation, StringComparison.Ordinal))
                return DemoOperationResult.Failure("Пароли не совпадают.", current);
            return Commit(current with { Account = current.Account with { PasswordChangedAt = timeProvider.GetUtcNow() } },
                "Демо-пароль изменён. Пароль не сохраняется.");
        }
    }

    public DemoOperationResult BeginEmailChange(string email)
    {
        lock (gate)
        {
            if (!System.Net.Mail.MailAddress.TryCreate(email?.Trim(), out var parsed) ||
                !string.Equals(parsed.Address, email?.Trim(), StringComparison.OrdinalIgnoreCase))
                return DemoOperationResult.Failure("Введите корректный адрес электронной почты.", current);
            return Commit(current with { Account = current.Account with { PendingEmail = parsed.Address } },
                "Демо-код подтверждения: 246810");
        }
    }

    public DemoOperationResult ConfirmEmailChange(string code)
    {
        lock (gate)
        {
            if (current.Account.PendingEmail is null)
                return DemoOperationResult.Failure("Сначала укажите новый адрес.", current);
            if (!string.Equals(code?.Trim(), "246810", StringComparison.Ordinal))
                return DemoOperationResult.Failure("Код не подошёл. Демо-код: 246810", current);
            return Commit(current with { Account = current.Account with { Email = current.Account.PendingEmail,
                PendingEmail = null, EmailVerified = true } }, "Электронная почта подтверждена.");
        }
    }

    public DemoOperationResult BeginPhoneChange(string phone)
    {
        lock (gate)
        {
            var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length < 10 || digits.Length > 15)
                return DemoOperationResult.Failure("Введите номер телефона от 10 до 15 цифр.", current);
            return Commit(current with { Account = current.Account with { PendingPhone = phone.Trim() } },
                "Демо-SMS код: 135790");
        }
    }

    public DemoOperationResult ConfirmPhoneChange(string code)
    {
        lock (gate)
        {
            if (current.Account.PendingPhone is null)
                return DemoOperationResult.Failure("Сначала укажите номер телефона.", current);
            if (!string.Equals(code?.Trim(), "135790", StringComparison.Ordinal))
                return DemoOperationResult.Failure("Код не подошёл. Демо-код: 135790", current);
            return Commit(current with { Account = current.Account with { Phone = current.Account.PendingPhone,
                PendingPhone = null, PhoneVerified = true } }, "Номер телефона подтверждён.");
        }
    }

    public DemoOperationResult SetTwoFactor(bool enabled)
    {
        lock (gate)
        {
            if (current.Account.TwoFactorEnabled == enabled)
                return DemoOperationResult.Failure(enabled ? "Двухфакторная защита уже включена." : "Двухфакторная защита уже выключена.", current);
            var codes = enabled ? new[] { "BR-A7K2-P9M4", "BR-D3Q8-T5V1", "BR-H6N2-W4X9", "BR-L8C5-Z1R7" } : [];
            return Commit(current with { Account = current.Account with { TwoFactorEnabled = enabled, RecoveryCodes = codes } },
                enabled ? "2FA включена. Демо-коды восстановления сохранены." : "2FA выключена.");
        }
    }

    public DemoOperationResult MarkNotificationRead(string notificationId)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(notificationId) || !current.Notifications.Any(x => x.Id == notificationId))
                return DemoOperationResult.Failure("Уведомление не найдено.", current);
            return Commit(current with { Notifications = current.Notifications.Select(x =>
                x.Id == notificationId ? x with { IsRead = true } : x).ToArray() }, "Уведомление отмечено прочитанным.");
        }
    }

    public DemoOperationResult MarkAllNotificationsRead()
    {
        lock (gate)
            return Commit(current with { Notifications = current.Notifications.Select(x => x with { IsRead = true }).ToArray() },
                "Все уведомления отмечены прочитанными.");
    }

    public DemoOperationResult CreateSupportTicket(string category, string description, string? attachmentName)
    {
        var draft = new DemoSupportTicketDraft(
            "Обращение в поддержку", category, description, [],
            "", "", "Не указана", "Среднее",
            new DemoSupportTechnicalInfo("unknown", "unknown", "unknown", "unknown", "unknown", timeProvider.GetUtcNow()));
        var paths = string.IsNullOrWhiteSpace(attachmentName) ? Array.Empty<string>() : new[] { attachmentName };
        return CreateSupportTicket(draft, paths);
    }

    public DemoOperationResult CreateSupportTicket(
        DemoSupportTicketDraft draft,
        IReadOnlyList<string> attachmentSourcePaths)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(attachmentSourcePaths);
        lock (gate)
        {
            var title = (draft.Title ?? string.Empty).Trim();
            if (title.Length is < 3 or > 120)
                return DemoOperationResult.Failure("Заголовок должен содержать от 3 до 120 символов.", current);
            // Keep the previous category identifiers accepted for older local tickets
            // and compatibility callers while the UI presents the expanded categories.
            var legacyCategory = draft.Category is "Техническая проблема" or "Платёж/магазин" or "Аккаунт";
            if (!DemoSupportTicketDraft.SupportedCategories.Contains(draft.Category, StringComparer.Ordinal) &&
                !legacyCategory)
                return DemoOperationResult.Failure("Выберите категорию обращения.", current);
            var text = (draft.Description ?? string.Empty).Trim();
            if (text.Length is < 10 or > 4000)
                return DemoOperationResult.Failure("Подробное описание должно содержать от 10 до 4000 символов.", current);
            var steps = (draft.ReproductionSteps ?? []).Select(x => (x ?? string.Empty).Trim())
                .Where(x => x.Length > 0).Take(50).ToArray();
            if (steps.Any(x => x.Length > 500))
                return DemoOperationResult.Failure("Шаг не должен превышать 500 символов.", current);
            if (draft.ExpectedResult?.Length > 2000 || draft.ActualResult?.Length > 2000)
                return DemoOperationResult.Failure("Ожидаемый и фактический результат ограничены 2000 символами.", current);
            if (draft.TechnicalInfo is null)
                return DemoOperationResult.Failure("Не удалось собрать техническую информацию.", current);

            var ticketId = Guid.NewGuid().ToString("N");
            IReadOnlyList<DemoSupportAttachment> attachments = [];
            try
            {
                if (attachmentSourcePaths.Count > 0)
                {
                    if (attachmentRepository is null)
                        return DemoOperationResult.Failure("Локальное хранилище вложений не настроено.", current);
                    attachments = attachmentRepository.Save(ticketId, attachmentSourcePaths);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return DemoOperationResult.Failure("Не удалось сохранить вложения: " + ex.Message, current);
            }

            var ticket = new DemoSupportTicket(ticketId, draft.Category, text,
                attachments.FirstOrDefault()?.FileName, "Открыто", timeProvider.GetUtcNow())
            {
                Title = title,
                ReproductionSteps = steps,
                ExpectedResult = (draft.ExpectedResult ?? string.Empty).Trim(),
                ActualResult = (draft.ActualResult ?? string.Empty).Trim(),
                Frequency = (draft.Frequency ?? string.Empty).Trim(),
                Impact = (draft.Impact ?? string.Empty).Trim(),
                Attachments = attachments,
                TechnicalInfo = draft.TechnicalInfo
            };
            var result = Commit(current with { SupportTickets = new[] { ticket }.Concat(current.SupportTickets).Take(200).ToArray() },
                $"Обращение #{ticket.Id[..8]} создано.");
            if (!result.Succeeded && attachments.Count > 0)
            {
                try { attachmentRepository?.Delete(ticketId); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return result;
        }
    }

    public DemoOperationResult LogoutOtherSessions()
    {
        lock (gate)
        {
            var active = current.Sessions.FirstOrDefault(x => x.IsCurrent);
            IReadOnlyList<DemoSession> retained = active is null ? Array.Empty<DemoSession>() : new[] { active };
            return Commit(current with { Sessions = retained }, "Другие демонстрационные сессии завершены.");
        }
    }
    public DemoOperationResult RecordActivity(string description)
    {
        lock (gate)
        {
            var text = (description ?? string.Empty).Trim();
            if (text.Length is < 3 or > 200)
                return DemoOperationResult.Failure("Описание активности должно содержать от 3 до 200 символов.", current);
            return Commit(current, text);
        }
    }

    private DemoOperationResult Commit(DemoLedger next, string message)
    {
        try
        {
            var activity = new DemoActivityEvent(Guid.NewGuid().ToString("N"), message, timeProvider.GetUtcNow());
            next = (next with { Activity = new[] { activity }.Concat(next.Activity).Take(500).ToArray() }).Normalize();
            repository.Save(next); current = next; PersistenceError = null;
            return DemoOperationResult.Success(message, current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { PersistenceError = ex.Message; return DemoOperationResult.Failure("Не удалось сохранить данные. Изменения отменены.", current); }
    }

    private IReadOnlyList<DemoTransaction> Add(DemoLedger state, string kind, string description, int amount)
        => Prepend(state, new DemoTransaction(Guid.NewGuid().ToString("N"), kind, description, amount, timeProvider.GetUtcNow()));
    private static IReadOnlyList<DemoTransaction> Prepend(DemoLedger state, DemoTransaction tx)
        => new[] { tx }.Concat(state.Transactions).Take(500).ToArray();
}
