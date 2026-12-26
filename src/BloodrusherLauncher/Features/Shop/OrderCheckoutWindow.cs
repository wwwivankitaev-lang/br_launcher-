using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Security.Cryptography;
using Bloodrusher.Application.Commerce;
using QRCoder;

namespace BloodrusherLauncher;

/// <summary>One themed checkout surface for every catalog item and order-history entry.</summary>
public sealed class OrderCheckoutWindow : Window
{
    private enum Screen { Review, PaymentMethod, Confirmation, Payment, CardForm, Secure, Processing, Result, History, CoinPackages }

    private readonly LauncherPageContext context;
    private readonly IDemoCheckoutService checkout;
    private readonly StackPanel body = new();
    private readonly DispatcherTimer expiryTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Screen screen;
    private StoreProduct? product;
    private DemoOrder? order;
    private string? selectedMethodId;
    private string? methodFilter;
    private string searchText = "";
    private bool busy;
    private TextBlock? countdownLabel;
    private TextBox? cardNumberInput;
    private TextBox? cardNameInput;
    private TextBox? cardExpiryInput;
    private PasswordBox? cardCvvInput;
    private TextBox? cardCvvVisibleInput;
    private TextBox? secureCodeInput;
    private TextBlock? cardPreviewName;
    private TextBlock? cardPreviewNumber;
    private TextBlock? cardErrors;
    private TextBlock? secureErrors;
    private string secureCode = "";
    private int secureFailures;
    private bool isShowingCvv;

    public OrderCheckoutWindow(
        LauncherPageContext context,
        IDemoCheckoutService checkout,
        Window owner,
        string? productId = null,
        string? orderId = null,
        bool showCoinPackages = false)
    {
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.checkout = checkout ?? throw new ArgumentNullException(nameof(checkout));
        Owner = owner ?? throw new ArgumentNullException(nameof(owner));
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        Background = context.Brush("#FF100B12");
        Width = 760;
        Height = 650;
        MinWidth = 620;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = "Bloodrusher · заказ";
        expiryTimer.Tick += async (_, _) => await CheckExpiryAsync();
        Closed += (_, _) => { expiryTimer.Stop(); ClearSensitiveData(); };

        var root = new Border
        {
            Background = context.Brush("#FF171119"),
            BorderBrush = context.LineBrush(),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18)
        };
        var layout = new DockPanel();
        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headerText = context.Text("BLOODRUSHER  ·  ЗАКАЗ", 10, true, "#FFE05A64", false, 1.4);
        headerText.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(headerText);
        var close = Button("Закрыть  ×", CloseCurrentAsync);
        close.MinWidth = 92;
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
            Background = Brushes.Transparent
        };
        layout.Children.Add(scroll);
        root.Child = layout;
        Content = root;

        if (orderId is not null)
        {
            order = checkout.FindOrder(orderId);
            product = order is null ? null : checkout.FindProduct(order.ProductId);
            screen = order is null ? Screen.History : Screen.Result;
            if (order is not null) selectedMethodId = order.PaymentMethodId;
        }
        else if (productId is not null)
        {
            product = checkout.FindProduct(productId);
            screen = Screen.Review;
        }
        else screen = showCoinPackages ? Screen.CoinPackages : Screen.History;
        Render();
    }

    private Brush accent => context.AccentBrush();
    private Brush line => context.LineBrush();
    private TextBlock T(string value, double size = 13, bool bold = false, string? color = null)
        => context.Text(value, size, bold, color ?? "#FFF3EEF0", false, 1.4);
    private Border Card(UIElement content, Thickness? padding = null)
        => context.Card(content, padding ?? new Thickness(13), false, null, null, false);
    private Button Button(string value, Action action, bool primary = false)
    {
        var result = context.Button(value, (_, _) => action(), false);
        if (primary) result.Style = context.PrimaryButtonStyle();
        return result;
    }

    private void Render()
    {
        expiryTimer.Stop();
        countdownLabel = null;
        body.Children.Clear();
        switch (screen)
        {
            case Screen.Review: RenderReview(); break;
            case Screen.PaymentMethod: RenderMethods(); break;
            case Screen.Confirmation: RenderConfirmation(); break;
            case Screen.Payment: RenderPayment(); break;
            case Screen.CardForm: RenderCardForm(); break;
            case Screen.Secure: RenderSecure(); break;
            case Screen.Processing: RenderProcessing(); break;
            case Screen.Result: RenderResult(); break;
            case Screen.CoinPackages: RenderCoinPackages(); break;
            default: RenderHistory(); break;
        }
    }

    private void RenderReview()
    {
        if (product is null) { RenderMissingProduct(); return; }
        body.Children.Add(T("Проверка заказа", 22, true));
        body.Children.Add(T("Все цены каталога указаны в рублях. Платёж полностью демонстрационный.", 11));
        body.Children.Add(ProductCard(product));
        var details = new StackPanel();
        details.Children.Add(T("Категория: " + product.Category, 12, true));
        if (product.DiscountMinorUnits > 0)
        {
            details.Children.Add(T("Цена: " + StorePrice.Format(product.PriceMinorUnits, product.CurrencyCode), 12, false, "#FFB8ADB5"));
            details.Children.Add(T("Скидка: −" + StorePrice.Format(product.DiscountMinorUnits, product.CurrencyCode), 12, true, "#FF69D889"));
        }
        details.Children.Add(T("Итого: " + StorePrice.Format(product.AmountDueMinorUnits, product.CurrencyCode), 19, true, "#FFFFD05A"));
        if (product.BrAmount is > 0)
        {
            var amount = product.BrAmount.Value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
            details.Children.Add(T("Начисление после оплаты: +" + amount + " BR", 12, true));
            details.Children.Add(T("Баланс после покупки: " +
                checkout.BrBalance.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) +
                " + " + amount + " BR", 11));
        }
        if (!string.IsNullOrWhiteSpace(product.Duration))
            details.Children.Add(T("Срок действия: " + product.Duration, 11));
        if (!string.IsNullOrWhiteSpace(product.UsageNotice))
            details.Children.Add(T("Особенности: " + product.UsageNotice, 11));
        details.Children.Add(T("Никакие деньги не списываются.", 11, true, "#FFFFA8AE"));
        body.Children.Add(Card(details));
        if (checkout.IsPurchased(product.Id))
        {
            body.Children.Add(T("Этот товар уже отмечен как приобретённый в локальной демо-модели.", 12, true, "#FF69D889"));
            body.Children.Add(Button("Закрыть", CloseCurrentAsync));
            return;
        }
        var actions = Row();
        actions.Children.Add(Button("Вернуться в магазин", CloseCurrentAsync));
        actions.Children.Add(Button("Продолжить", CreateOrder, true));
        body.Children.Add(actions);
    }

    private UIElement ProductCard(StoreProduct item)
    {
        var art = new Border
        {
            Height = 142,
            CornerRadius = new CornerRadius(9),
            ClipToBounds = true,
            Background = context.ArtworkBrush(item.ImageKey),
            Child = new Border
            {
                Background = new LinearGradientBrush(Color.FromArgb(8, 0, 0, 0), Color.FromArgb(210, 8, 5, 11), 90),
                VerticalAlignment = VerticalAlignment.Stretch
            }
        };
        var header = new StackPanel { Margin = new Thickness(12, 0, 12, 12), VerticalAlignment = VerticalAlignment.Bottom };
        header.Children.Add(T(item.Category.ToUpperInvariant(), 9, true, "#FFFF7580"));
        header.Children.Add(T(item.Name, 20, true));
        var grid = new Grid();
        grid.Children.Add(art);
        grid.Children.Add(header);
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(T(item.Description, 12));
        return Card(panel, new Thickness(8));
    }

    private void RenderMethods()
    {
        if (order is null || product is null) { RenderMissingProduct(); return; }
        body.Children.Add(T("Способ оплаты", 22, true));
        body.Children.Add(T("Выберите способ для демонстрационного сценария.", 11));
        foreach (var method in checkout.PaymentMethods)
        {
            var selected = selectedMethodId == method.Id;
            var inner = new Grid { Margin = new Thickness(2) };
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = T(method.Icon, 22, true, selected ? "#FFFF7580" : "#FFB8ADB5");
            icon.Margin = new Thickness(6, 0, 13, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            inner.Children.Add(icon);
            var info = new StackPanel();
            info.Children.Add(T(method.Name, 14, true));
            info.Children.Add(T(method.Description, 10));
            Grid.SetColumn(info, 1);
            inner.Children.Add(info);
            var state = T(!method.IsEnabled ? "Выключен" : selected ? "✓ Выбран" : "Выбрать", 10, true);
            state.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(state, 2);
            inner.Children.Add(state);
            var button = Button("", () => { selectedMethodId = method.Id; Render(); });
            button.Content = inner;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.BorderBrush = selected ? accent : line;
            button.BorderThickness = new Thickness(selected ? 2 : 1);
            button.IsEnabled = method.IsEnabled;
            button.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(button);
        }
        var actions = Row();
        actions.Children.Add(Button("Назад", () => { screen = Screen.Review; Render(); }));
        var next = Button("Продолжить", () => { screen = Screen.Confirmation; Render(); }, true);
        next.IsEnabled = selectedMethodId is not null &&
            checkout.PaymentMethods.Any(x => x.Id == selectedMethodId && x.IsEnabled);
        actions.Children.Add(next);
        body.Children.Add(actions);
    }

    private void RenderConfirmation()
    {
        if (order is null || product is null) { RenderMissingProduct(); return; }
        var method = checkout.PaymentMethods.FirstOrDefault(x => x.Id == selectedMethodId);
        body.Children.Add(T("Подтверждение заказа", 22, true));
        var summary = new StackPanel();
        summary.Children.Add(T("Номер: " + order.Id, 12, true));
        summary.Children.Add(T("Товар: " + order.ProductName, 14, true));
        summary.Children.Add(T("Итого: " + StorePrice.Format(order.AmountMinorUnits, order.CurrencyCode), 18, true, "#FFFFD05A"));
        summary.Children.Add(T("Способ: " + (method?.Name ?? "не выбран"), 12));
        summary.Children.Add(T("Статус: создан · demo", 11));
        body.Children.Add(Card(summary));
        body.Children.Add(T("Нажатие «Начать демо-оплату» не обращается в банк и не списывает деньги.", 11, true, "#FFFFA8AE"));
        var actions = Row();
        actions.Children.Add(Button("Назад", () => { screen = Screen.PaymentMethod; Render(); }));
        actions.Children.Add(Button("Оплатить · демо", BeginPaymentAsync, true));
        body.Children.Add(actions);
    }

    private async void BeginPaymentAsync()
    {
        if (busy || order is null || selectedMethodId is null) return;
        busy = true;
        RenderProcessing();
        var result = await checkout.BeginPaymentAsync(order.Id, selectedMethodId);
        busy = false;
        if (!result.Succeeded || result.Value is null)
        {
            order = result.Value ?? order;
            screen = Screen.Result;
            Render();
            AddError(result.Message);
            return;
        }
        order = result.Value;
        screen = order.PaymentMethodId == "card" ? Screen.CardForm : Screen.Payment;
        Render();
    }

    private void RenderPayment()
    {
        if (order is null) { RenderMissingProduct(); return; }
        var method = checkout.PaymentMethods.FirstOrDefault(x => x.Id == order.PaymentMethodId);
        body.Children.Add(T("Демо-оплата", 22, true));
        body.Children.Add(T("Заказ " + order.Id + " · " + StorePrice.Format(order.AmountMinorUnits, order.CurrencyCode), 13, true));
        body.Children.Add(T("Оплата не подключена к банку. Выберите сценарий, который хотите проверить.", 11, true, "#FFFFA8AE"));
        if (method?.Id == "sbp")
        {
            var qr = DemoQr(order.Id);
            if (qr is FrameworkElement qrElement) qrElement.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(Card(qr, new Thickness(12)));
            var note = T("ДЕМО QR · НЕ СКАНИРОВАТЬ · НЕ СОДЕРЖИТ ПЛАТЁЖНЫХ РЕКВИЗИТОВ", 10, true, "#FFFF7580");
            note.TextAlignment = TextAlignment.Center;
            body.Children.Add(note);
        }
        else if (method?.Id == "card")
        {
            var card = new StackPanel();
            card.Children.Add(T("Демонстрационная форма карты · поля не принимают данные", 11, true));
            card.Children.Add(ReadOnlyCardField("Номер карты", "••••  ••••  ••••  4242"));
            var row = Row();
            row.Children.Add(ReadOnlyCardField("Срок", "MM / YY"));
            row.Children.Add(ReadOnlyCardField("Код", "•••"));
            card.Children.Add(row);
            card.Children.Add(T("Не вводите настоящие реквизиты. Никакие данные карты не сохраняются.", 10, true, "#FFFFA8AE"));
            body.Children.Add(Card(card));
        }
        countdownLabel = T("", 11, true);
        body.Children.Add(countdownLabel);
        UpdateCountdown();
        expiryTimer.Start();
        var scenarios = Row();
        scenarios.Children.Add(Button("Симулировать успех", () => ProcessOutcomeAsync(DemoPaymentOutcome.Succeed), true));
        scenarios.Children.Add(Button("Симулировать ошибку", () => ProcessOutcomeAsync(DemoPaymentOutcome.Fail)));
        body.Children.Add(scenarios);
        var other = Row();
        other.Children.Add(Button("Отменить заказ", () => ProcessOutcomeAsync(DemoPaymentOutcome.Cancel)));
        other.Children.Add(Button("Симулировать таймаут", () => ProcessOutcomeAsync(DemoPaymentOutcome.Expire)));
        body.Children.Add(other);
    }

    private UIElement ReadOnlyCardField(string title, string value)
    {
        var panel = new StackPanel { Margin = new Thickness(3) };
        panel.Children.Add(T(title, 9, true));
        panel.Children.Add(new TextBox
        {
            Text = value, IsReadOnly = true, IsTabStop = false,
            Background = context.Brush("#FF211820"), Foreground = Brushes.White,
            BorderBrush = line, BorderThickness = new Thickness(1), Padding = new Thickness(9),
            Margin = new Thickness(0, 3, 0, 5)
        });
        return panel;
    }

    private UIElement DemoQr(string seed)
    {
        const int size = 21;
        var qr = new UniformGrid { Rows = size, Columns = size, Width = 168, Height = 168, Background = Brushes.White };
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dark = IsFinder(x, y, 0, 0) || IsFinder(x, y, size - 7, 0) || IsFinder(x, y, 0, size - 7)
                ? IsFinderDark(x, y, 0, 0) || IsFinderDark(x, y, size - 7, 0) || IsFinderDark(x, y, 0, size - 7)
                : ((seed[(x * 11 + y * 7) % seed.Length] + x * 3 + y * 5) & 1) == 0;
            qr.Children.Add(new Border { Background = dark ? Brushes.Black : Brushes.White, Margin = new Thickness(.2) });
        }
        return qr;
    }

    private static bool IsFinder(int x, int y, int left, int top)
        => x >= left && x < left + 7 && y >= top && y < top + 7;

    private static bool IsFinderDark(int x, int y, int left, int top)
    {
        var dx = x - left; var dy = y - top;
        return dx == 0 || dy == 0 || dx == 6 || dy == 6 ||
            (dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4);
    }

    private async Task ProcessOutcomeAsync(DemoPaymentOutcome outcome)
    {
        if (busy || order?.PaymentAttemptId is null) return;
        busy = true;
        screen = Screen.Processing;
        Render();
        try { await Task.Delay(420); }
        catch (TaskCanceledException) { }
        var result = await checkout.SimulatePaymentAsync(order.Id, order.PaymentAttemptId, outcome);
        busy = false;
        if (result.Value is not null) order = result.Value;
        screen = Screen.Result;
        Render();
        if (!result.Succeeded) AddError(result.Message);
    }

    private void RenderProcessing()
    {
        body.Children.Clear();
        body.Children.Add(T("Обработка демонстрационного сценария…", 22, true));
        body.Children.Add(T("Никакой запрос в банк не отправляется.", 12));
        var spinner = new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 16, 0, 16) };
        body.Children.Add(Card(spinner));
    }

    private void RenderResult()
    {
        if (order is null) { RenderMissingProduct(); return; }
        expiryTimer.Stop();
        body.Children.Add(T(ResultTitle(order.Status), 22, true,
            order.Status == DemoOrderStatus.Paid ? "#FF69D889" : "#FFFF7580"));
        var summary = new StackPanel();
        summary.Children.Add(T("Заказ: " + order.Id, 12, true));
        summary.Children.Add(T("Товар: " + order.ProductName, 14, true));
        summary.Children.Add(T("Оплачено: " + StorePrice.Format(order.AmountMinorUnits, order.CurrencyCode), 17, true));
        summary.Children.Add(T("Способ: " + (checkout.PaymentMethods.FirstOrDefault(x => x.Id == order.PaymentMethodId)?.Name ?? "не выбран"), 11));
        summary.Children.Add(T("Дата: " + (order.CompletedAt ?? order.CreatedAt).ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"), 11));
        summary.Children.Add(T("Статус: " + StatusLabel(order.Status), 11, true));
        body.Children.Add(Card(summary));
        if (order.Status == DemoOrderStatus.Paid)
            body.Children.Add(T("Покупка отмечена локально. Игровая выдача не выполнялась.", 11, true));
        else if (order.FailureReason is not null)
            body.Children.Add(T("Причина: " + order.FailureReason, 11));
        var actions = Row();
        if (order.Status is DemoOrderStatus.Failed or DemoOrderStatus.Cancelled or DemoOrderStatus.Expired)
            actions.Children.Add(Button("Попробовать снова", RetryAsync, true));
        actions.Children.Add(Button("История заказов", () => { screen = Screen.History; Render(); }));
        actions.Children.Add(Button("Вернуться в магазин", CloseCurrentAsync));
        body.Children.Add(actions);
    }

    private async void RetryAsync()
    {
        if (busy || order is null || order.PaymentMethodId is null) return;
        busy = true;
        RenderProcessing();
        var result = await checkout.RetryAsync(order.Id, order.PaymentMethodId);
        busy = false;
        if (result.Value is not null) order = result.Value;
        if (result.Succeeded) { screen = Screen.Payment; Render(); }
        else { screen = Screen.Result; Render(); AddError(result.Message); }
    }

    private void RenderHistory()
    {
        var heading = T("История заказов", 22, true);
        body.Children.Add(heading);
        body.Children.Add(T("Фильтр по статусу и поиск по номеру заказа или товару.", 11));
        var rows = new StackPanel();
        var search = new TextBox
        {
            Text = searchText, Margin = new Thickness(0, 7, 0, 6), Padding = new Thickness(9),
            Background = context.Brush("#FF211820"), Foreground = Brushes.White, BorderBrush = line,
            BorderThickness = new Thickness(1), CaretBrush = Brushes.White
        };
        search.TextChanged += (_, _) => { searchText = search.Text; RefreshHistoryRows(rows); };
        body.Children.Add(search);
        var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        AddFilter(filters, "Все", null);
        AddFilter(filters, "Ожидают", DemoOrderStatus.Pending);
        AddFilter(filters, "Оплачены", DemoOrderStatus.Paid);
        AddFilter(filters, "Отменены", DemoOrderStatus.Cancelled);
        AddFilter(filters, "Ошибки", DemoOrderStatus.Failed);
        AddFilter(filters, "Истекли", DemoOrderStatus.Expired);
        body.Children.Add(filters);
        body.Children.Add(rows);
        RefreshHistoryRows(rows);
    }

    private void AddFilter(Panel panel, string label, DemoOrderStatus? status)
    {
        var button = Button(label, () =>
        {
            methodFilter = status?.ToString();
            Render();
        });
        button.Margin = new Thickness(0, 2, 5, 2);
        button.BorderBrush = methodFilter == status?.ToString() ? accent : line;
        panel.Children.Add(button);
    }

    private void RefreshHistoryRows(Panel rows)
    {
        rows.Children.Clear();
        var status = Enum.TryParse<DemoOrderStatus>(methodFilter, out var parsed) ? parsed : (DemoOrderStatus?)null;
        var matches = checkout.SearchOrders(status, searchText);
        if (matches.Count == 0)
        {
            rows.Children.Add(Card(T("Заказы не найдены.", 12)));
            return;
        }
        foreach (var item in matches)
        {
            var content = new StackPanel();
            content.Children.Add(T(item.Id + " · " + StatusLabel(item.Status), 12, true));
            content.Children.Add(T(item.ProductName + " · " + StorePrice.Format(item.AmountMinorUnits, item.CurrencyCode), 13));
            content.Children.Add(T(item.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), 10));
            var details = Button("Подробнее", () => ShowOrder(item.Id));
            content.Children.Add(details);
            rows.Children.Add(Card(content, new Thickness(10)));
        }
        if (checkout.Purchases.Count > 0)
        {
            rows.Children.Add(T("Приобретено в демо", 15, true));
            foreach (var item in checkout.Purchases)
                rows.Children.Add(Card(T(item.ProductName + " · " + item.PurchasedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm") + " · " + item.Status, 11)));
        }
    }

    private void ShowOrder(string id)
    {
        order = checkout.FindOrder(id);
        if (order is null) { screen = Screen.History; Render(); return; }
        product = checkout.FindProduct(order.ProductId);
        selectedMethodId = order.PaymentMethodId;
        screen = order.Status == DemoOrderStatus.Pending ? Screen.Payment :
            order.Status == DemoOrderStatus.Created ? Screen.PaymentMethod : Screen.Result;
        Render();
    }

    private void CreateOrder()
    {
        if (busy || product is null) return;
        busy = true;
        var result = checkout.CreateOrder(product.Id);
        busy = false;
        if (!result.Succeeded || result.Value is null)
        {
            AddError(result.Message);
            return;
        }
        order = result.Value;
        screen = Screen.PaymentMethod;
        Render();
    }

    private async Task CheckExpiryAsync()
    {
        if (order is null || screen != Screen.Payment) { expiryTimer.Stop(); return; }
        var remaining = order.ExpiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            expiryTimer.Stop();
            await ProcessOutcomeAsync(DemoPaymentOutcome.Expire);
            return;
        }
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        if (countdownLabel is null || order is null) return;
        var remaining = order.ExpiresAt - DateTimeOffset.UtcNow;
        countdownLabel.Text = "Время заказа: " + Math.Max(0, (int)remaining.TotalMinutes).ToString("00") + ":" +
            Math.Max(0, remaining.Seconds).ToString("00");
    }

    private async void CloseCurrentAsync()
    {
        expiryTimer.Stop();
        if (order is not null && order.Status is DemoOrderStatus.Created or DemoOrderStatus.Pending)
            await checkout.CancelAsync(order.Id);
        Close();
    }

    private void RenderMissingProduct()
    {
        body.Children.Add(T("Товар или заказ не найден.", 18, true));
        body.Children.Add(Button("История заказов", () => { screen = Screen.History; Render(); }));
        body.Children.Add(Button("Закрыть", CloseCurrentAsync));
    }

    private void AddError(string message)
    {
        var error = T(message, 11, true, "#FFFF7580");
        error.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(error);
    }

    private StackPanel Row() => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };

    private static string StatusLabel(DemoOrderStatus status) => status switch
    {
        DemoOrderStatus.Created => "Создан",
        DemoOrderStatus.Pending => "Ожидает оплаты",
        DemoOrderStatus.Processing => "Обрабатывается",
        DemoOrderStatus.Paid => "Оплачен (демо)",
        DemoOrderStatus.Cancelled => "Отменён",
        DemoOrderStatus.Failed => "Ошибка оплаты",
        DemoOrderStatus.Expired => "Время истекло",
        DemoOrderStatus.Refunded => "Возврат",
        _ => status.ToString()
    };

    private static string ResultTitle(DemoOrderStatus status) => status switch
    {
        DemoOrderStatus.Paid => "Оплата завершена · демо",
        DemoOrderStatus.Cancelled => "Заказ отменён",
        DemoOrderStatus.Expired => "Время оплаты истекло",
        DemoOrderStatus.Failed => "Оплата не прошла",
        _ => "Статус заказа: " + StatusLabel(status)
    };
}
