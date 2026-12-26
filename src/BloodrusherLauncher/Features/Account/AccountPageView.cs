using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Bloodrusher.Application.Demo;
using Bloodrusher.Application.Features;

namespace BloodrusherLauncher;

public sealed class AccountPageView : UserControl
{
    private readonly LauncherPageContext context;
    private readonly IDemoLedgerService ledger;
    private readonly AccountPageViewModel viewModel;
    private readonly StackPanel sectionContent = new();
    private readonly TextBlock status = new();
    private readonly ScrollViewer accountScroll = new();
    private readonly List<TextBox> reproductionSteps = [];
    private readonly List<string> attachmentPaths = [];
    private readonly StackPanel attachmentList = new();
    private Button? accountTab;
    private Button? securityTab;
    private Button? activityTab;
    private TextBox? supportTitle;
    private ComboBox? supportCategory;
    private TextBox? supportDescription;
    private TextBox? expectedResult;
    private TextBox? actualResult;
    private ComboBox? frequency;
    private ComboBox? impact;
    private readonly TextBox email = new();
    private readonly TextBox emailCode = new();
    private readonly TextBox phone = new();
    private readonly TextBox phoneCode = new();

    public AccountPageView(LauncherPageContext context, IDemoLedgerService ledger, AccountPageViewModel viewModel)
    {
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        Build();
    }

    private Brush CardBrush => context.CardBrush();
    private Brush LineBrush => context.LineBrush();
    private Brush MutedBrush => context.MutedBrush();
    private TextBlock T(string value, double size = 12, bool bold = false, string? color = null)
        => context.Text(value, size, bold, color ?? "#FFF3EEF0", false, 1.3);
    private Button B(string label, RoutedEventHandler action, bool primary = false)
    {
        var button = context.Button(label, action, true);
        if (primary) button.Style = context.PrimaryButtonStyle();
        button.MinHeight = 30;
        button.Padding = new Thickness(10, 4, 10, 4);
        return button;
    }
    private Border Card(UIElement content)
        => context.Card(content, new Thickness(11), false, null, null, false);

    private TextBox Input(string tooltip, bool multiline = false, int maxLength = 0)
    {
        var box = new TextBox
        {
            ToolTip = tooltip,
            Margin = new Thickness(0, 3, 0, 6),
            Padding = new Thickness(8, 6, 8, 6),
            Background = CardBrush,
            Foreground = Brushes.White,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CaretBrush = Brushes.White,
            SelectionBrush = context.AccentBrush(),
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            AcceptsReturn = multiline,
            MinHeight = multiline ? 60 : 30,
            MaxLength = maxLength,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        return box;
    }

    private void Build()
    {
        var root = new DockPanel { LastChildFill = true };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(T("Аккаунт и безопасность", 22, true));
        header.Children.Add(T("Локальный демо-профиль. Коды и пароли не отправляются.", 10, false, "#FFB8ADB5"));

        var tabs = new UniformGrid { Columns = 3, Margin = new Thickness(0, 7, 0, 4) };
        accountTab = B("Аккаунт", (_, _) => SelectSection("Аккаунт"));
        securityTab = B("Безопасность", (_, _) => SelectSection("Безопасность"));
        activityTab = B("Активность", (_, _) => SelectSection("Активность"));
        tabs.Children.Add(accountTab);
        tabs.Children.Add(securityTab);
        tabs.Children.Add(activityTab);
        header.Children.Add(tabs);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        status.Margin = new Thickness(0, 7, 0, 0);
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);

        accountScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        accountScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        accountScroll.CanContentScroll = false;
        accountScroll.Content = sectionContent;
        AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(OnAccountMouseWheel), true);
        root.Children.Add(accountScroll);
        Content = root;
        RenderSection();
    }

    private void SelectSection(string section)
    {
        viewModel.SelectSection(section);
        RenderSection();
        accountScroll.ScrollToTop();
    }

    private void RenderSection()
    {
        if (accountTab is not null) accountTab.BorderBrush = viewModel.SelectedSection == "Аккаунт" ? context.AccentBrush() : LineBrush;
        if (securityTab is not null) securityTab.BorderBrush = viewModel.SelectedSection == "Безопасность" ? context.AccentBrush() : LineBrush;
        if (activityTab is not null) activityTab.BorderBrush = viewModel.SelectedSection == "Активность" ? context.AccentBrush() : LineBrush;
        sectionContent.Children.Clear();
        switch (viewModel.SelectedSection)
        {
            case "Безопасность": BuildSecuritySection(); break;
            case "Активность": BuildActivitySection(); break;
            default: BuildAccountSection(); break;
        }
    }

    private void BuildAccountSection()
    {
        var account = ledger.Current.Account;
        var summary = new StackPanel();
        summary.Children.Add(T("ПРОФИЛЬ", 9, true, "#FFE05A64"));
        summary.Children.Add(T(account.Email + (account.EmailVerified ? " · подтверждена" : " · не подтверждена"), 14, true));
        summary.Children.Add(T(account.Phone + (account.PhoneVerified ? " · подтверждён" : " · не подтверждён"), 11, false, "#FFB8ADB5"));
        sectionContent.Children.Add(Card(summary));

        email.Text = account.PendingEmail ?? account.Email;
        emailCode.Text = "";
        ConfigureInput(email);
        ConfigureInput(emailCode);
        emailCode.ToolTip = "Демо-код 246810";
        var emailGrid = new Grid();
        emailGrid.ColumnDefinitions.Add(new ColumnDefinition());
        emailGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var emailFields = new StackPanel();
        emailFields.Children.Add(T("Новый адрес электронной почты", 12, true));
        emailFields.Children.Add(email);
        emailFields.Children.Add(emailCode);
        emailGrid.Children.Add(emailFields);
        var emailActions = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        emailActions.Children.Add(B("Отправить код", (_, _) => SetStatus(ledger.BeginEmailChange(email.Text).Message)));
        emailActions.Children.Add(B("Подтвердить", (_, _) => { SetStatus(ledger.ConfirmEmailChange(emailCode.Text).Message); RenderSection(); }));
        Grid.SetColumn(emailActions, 1);
        emailGrid.Children.Add(emailActions);
        sectionContent.Children.Add(Card(emailGrid));

        phone.Text = account.PendingPhone ?? account.Phone;
        phoneCode.Text = "";
        ConfigureInput(phone);
        ConfigureInput(phoneCode);
        phoneCode.ToolTip = "Демо-код 135790";
        var phoneGrid = new Grid();
        phoneGrid.ColumnDefinitions.Add(new ColumnDefinition());
        phoneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var phoneFields = new StackPanel();
        phoneFields.Children.Add(T("Телефон", 12, true));
        phoneFields.Children.Add(phone);
        phoneFields.Children.Add(phoneCode);
        phoneGrid.Children.Add(phoneFields);
        var phoneActions = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        phoneActions.Children.Add(B("Отправить SMS", (_, _) => SetStatus(ledger.BeginPhoneChange(phone.Text).Message)));
        phoneActions.Children.Add(B("Подтвердить", (_, _) => { SetStatus(ledger.ConfirmPhoneChange(phoneCode.Text).Message); RenderSection(); }));
        Grid.SetColumn(phoneActions, 1);
        phoneGrid.Children.Add(phoneActions);
        sectionContent.Children.Add(Card(phoneGrid));
    }

    private void BuildSecuritySection()
    {
        var account = ledger.Current.Account;
        var password = new Grid();
        password.ColumnDefinitions.Add(new ColumnDefinition());
        password.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var fields = new StackPanel();
        fields.Children.Add(T("Изменить пароль", 13, true));
        var newPassword = new PasswordBox { Margin = new Thickness(0, 4, 0, 4), Padding = new Thickness(8), Background = CardBrush, Foreground = Brushes.White, BorderBrush = LineBrush };
        var confirmPassword = new PasswordBox { Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(8), Background = CardBrush, Foreground = Brushes.White, BorderBrush = LineBrush };
        newPassword.ToolTip = "Новый пароль";
        confirmPassword.ToolTip = "Повторите пароль";
        fields.Children.Add(newPassword);
        fields.Children.Add(confirmPassword);
        password.Children.Add(fields);
        var save = B("Сохранить", (_, _) =>
        {
            var result = ledger.ChangePassword(newPassword.Password, confirmPassword.Password);
            newPassword.Clear();
            confirmPassword.Clear();
            SetStatus(result.Message);
            RenderSection();
        }, true);
        save.VerticalAlignment = VerticalAlignment.Center;
        save.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(save, 1);
        password.Children.Add(save);
        sectionContent.Children.Add(Card(password));

        var protection = new Grid();
        protection.ColumnDefinitions.Add(new ColumnDefinition());
        protection.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var protectionText = new StackPanel();
        protectionText.Children.Add(T("Двухфакторная защита", 13, true));
        protectionText.Children.Add(T(account.TwoFactorEnabled ? "Включена · демо-режим" : "Выключена", 10, false, "#FFB8ADB5"));
        protection.Children.Add(protectionText);
        var toggle = B(account.TwoFactorEnabled ? "Выключить" : "Включить", (_, _) =>
        {
            var enable = !ledger.Current.Account.TwoFactorEnabled;
            var result = ledger.SetTwoFactor(enable);
            SetStatus(result.Message);
            if (enable && result.Succeeded)
                context.ShowModal("Коды восстановления", string.Join(Environment.NewLine, result.State.Account.RecoveryCodes));
            RenderSection();
        });
        Grid.SetColumn(toggle, 1);
        protection.Children.Add(toggle);
        sectionContent.Children.Add(Card(protection));

        var sessions = new StackPanel();
        sessions.Children.Add(T("Сессии", 13, true));
        foreach (var session in ledger.Current.Sessions)
            sessions.Children.Add(T($"{session.Device} · {session.Location} · {(session.IsCurrent ? "текущая" : "активна")}", 10));
        var sessionRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        sessionRow.ColumnDefinitions.Add(new ColumnDefinition());
        sessionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sessionRow.Children.Add(T("Завершить остальные сеансы", 10));
        var logout = B("Завершить", (_, _) => { SetStatus(ledger.LogoutOtherSessions().Message); RenderSection(); });
        Grid.SetColumn(logout, 1);
        sessionRow.Children.Add(logout);
        sessions.Children.Add(sessionRow);
        sectionContent.Children.Add(Card(sessions));
    }

    private void BuildActivitySection()
    {
        // Put the report form first so the About-page support shortcut lands on
        // the actual form instead of making the user scroll past notifications.
        BuildSupportForm();
        BuildSupportHistory();

        var notifications = new StackPanel();
        notifications.Children.Add(T($"Уведомления · непрочитанных: {ledger.Current.Notifications.Count(x => !x.IsRead)}", 13, true));
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(B("Отметить все прочитанными", (_, _) => { SetStatus(ledger.MarkAllNotificationsRead().Message); RenderSection(); }));
        actions.Children.Add(B("Непрочитанные", (_, _) => BuildNotificationList(notifications, true)));
        actions.Children.Add(B("Все", (_, _) => BuildNotificationList(notifications, false)));
        notifications.Children.Add(actions);
        BuildNotificationList(notifications, false);
        sectionContent.Children.Add(Card(notifications));

        var activity = new StackPanel();
        activity.Children.Add(T("Журнал активности", 13, true));
        var history = ledger.Current.Activity.Take(25).ToArray();
        activity.Children.Add(B("Показать журнал", (_, _) => context.ShowModal("Журнал активности", history.Length == 0
            ? "Событий пока нет." : string.Join(Environment.NewLine, history.Select(x => $"{x.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {x.Description}")))));
        sectionContent.Children.Add(Card(activity));
    }

    private void BuildNotificationList(Panel panel, bool unreadOnly)
    {
        for (var index = panel.Children.Count - 1; index >= 1; index--)
            if (panel.Children[index] is FrameworkElement element && element.Tag as string == "notification-list")
                panel.Children.RemoveAt(index);
        var list = new StackPanel { Tag = "notification-list" };
        foreach (var item in ledger.Current.Notifications.OrderByDescending(x => x.CreatedAt).Take(20)
                     .Where(x => !unreadOnly || !x.IsRead))
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(T((item.IsRead ? "○ " : "● ") + item.Title, 10, true));
            var details = B("Открыть", (_, _) =>
            {
                context.ShowModal(item.Title, item.Body);
                if (!item.IsRead) { ledger.MarkNotificationRead(item.Id); RenderSection(); }
            });
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            list.Children.Add(row);
        }
        panel.Children.Add(list);
    }

    private void BuildSupportForm()
    {
        var form = new StackPanel();
        form.Children.Add(T("Сообщить об ошибке", 15, true));
        form.Children.Add(T("Данные сохраняются только локально. Вложения копируются в папку данных лаунчера после создания обращения.", 10, false, "#FFB8ADB5"));
        supportTitle = Input("Заголовок ошибки", maxLength: 120);
        form.Children.Add(T("Заголовок ошибки", 10, true));
        form.Children.Add(supportTitle);

        supportCategory = new ComboBox { ItemsSource = DemoSupportTicketDraft.SupportedCategories, SelectedIndex = 0, Margin = new Thickness(0, 3, 0, 6) };
        form.Children.Add(T("Категория проблемы", 10, true));
        form.Children.Add(supportCategory);

        supportDescription = Input("Подробно опишите проблему", multiline: true, maxLength: 4000);
        form.Children.Add(T("Подробное описание", 10, true));
        form.Children.Add(supportDescription);

        form.Children.Add(T("Шаги воспроизведения", 10, true));
        var stepsPanel = new StackPanel();
        reproductionSteps.Clear();
        AddReproductionStep(stepsPanel);
        form.Children.Add(stepsPanel);
        form.Children.Add(B("＋ Добавить шаг", (_, _) => AddReproductionStep(stepsPanel)));

        expectedResult = Input("Что должно было произойти", multiline: true, maxLength: 2000);
        actualResult = Input("Что произошло фактически", multiline: true, maxLength: 2000);
        form.Children.Add(T("Ожидаемый результат", 10, true));
        form.Children.Add(expectedResult);
        form.Children.Add(T("Фактический результат", 10, true));
        form.Children.Add(actualResult);

        frequency = Choice("Частота возникновения", "Каждый раз", "Часто", "Иногда", "Один раз");
        impact = Choice("Влияние на работу", "Критическое · запуск невозможен", "Высокое", "Среднее", "Низкое · косметическое");
        form.Children.Add(T("Частота возникновения", 10, true));
        form.Children.Add(frequency);
        form.Children.Add(T("Степень влияния", 10, true));
        form.Children.Add(impact);

        form.Children.Add(T("Вложения · изображения, видео и логи", 10, true));
        attachmentList.Children.Clear();
        form.Children.Add(attachmentList);
        form.Children.Add(B("＋ Добавить вложения", (_, _) => AddAttachments()));
        form.Children.Add(B("Создать обращение", (_, _) => CreateSupportTicket(), true));
        sectionContent.Children.Add(Card(form));
    }

    private void BuildSupportHistory()
    {
        var history = new StackPanel();
        history.Children.Add(T($"История обращений · {ledger.Current.SupportTickets.Count}", 13, true));
        foreach (var ticket in ledger.Current.SupportTickets.OrderByDescending(x => x.CreatedAt).Take(50))
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(T($"#{ticket.Id[..8]} · {ticket.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {ticket.Category} · {ticket.Status}", 9));
            var details = B("Подробности", (_, _) => ShowTicket(ticket));
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            history.Children.Add(row);
        }
        sectionContent.Children.Add(Card(history));
    }

    private void AddReproductionStep(Panel stepsPanel)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var input = Input($"Шаг {reproductionSteps.Count + 1}", maxLength: 500);
        reproductionSteps.Add(input);
        row.Children.Add(input);
        var remove = B("Удалить", (_, _) =>
        {
            reproductionSteps.Remove(input);
            stepsPanel.Children.Remove(row);
        });
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        stepsPanel.Children.Add(row);
    }

    private ComboBox Choice(string label, params string[] values)
        => new() { ItemsSource = values, SelectedIndex = 0, ToolTip = label, Margin = new Thickness(0, 3, 0, 6), Padding = new Thickness(4) };

    private void AddAttachments()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выбрать скриншоты, видео или логи",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "Поддерживаемые вложения|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.mov;*.webm;*.avi;*.mkv;*.log;*.txt;*.zip|Все файлы|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        foreach (var path in dialog.FileNames)
            if (!attachmentPaths.Contains(path, StringComparer.OrdinalIgnoreCase) && attachmentPaths.Count < 10)
                attachmentPaths.Add(path);
        RefreshAttachmentList();
    }

    private void RefreshAttachmentList()
    {
        attachmentList.Children.Clear();
        foreach (var path in attachmentPaths.ToArray())
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(T(Path.GetFileName(path), 9, false, "#FFB8ADB5"));
            var preview = B("Просмотр", (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    SetStatus("Не удалось открыть вложение: " + ex.Message);
                }
            });
            Grid.SetColumn(preview, 1);
            row.Children.Add(preview);
            var remove = B("Убрать", (_, _) => { attachmentPaths.Remove(path); RefreshAttachmentList(); });
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            attachmentList.Children.Add(row);
        }
    }

    private void CreateSupportTicket()
    {
        if (supportTitle is null || supportCategory is null || supportDescription is null ||
            expectedResult is null || actualResult is null || frequency is null || impact is null)
            return;
        var technical = new DemoSupportTechnicalInfo(
            context.LauncherVersionLabel(),
#if DEVELOPER_BUILD
            "Developer",
#else
            "Player",
#endif
            RuntimeInformation.OSDescription,
            $"{(int)SystemParameters.PrimaryScreenWidth}×{(int)SystemParameters.PrimaryScreenHeight}",
            context.CurrentTheme(),
            DateTimeOffset.Now);
        var draft = new DemoSupportTicketDraft(
            supportTitle.Text,
            supportCategory.SelectedItem?.ToString() ?? "",
            supportDescription.Text,
            reproductionSteps.Select(x => x.Text).ToArray(),
            expectedResult.Text,
            actualResult.Text,
            frequency.SelectedItem?.ToString() ?? "",
            impact.SelectedItem?.ToString() ?? "",
            technical);
        var result = ledger.CreateSupportTicket(draft, attachmentPaths.ToArray());
        SetStatus(result.Message);
        if (!result.Succeeded) return;
        var ticket = result.State.SupportTickets[0];
        context.ShowModal("Обращение создано", $"Номер: #{ticket.Id[..8]}\nДата: {ticket.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm}\nКатегория: {ticket.Category}\nСтатус: {ticket.Status}");
        attachmentPaths.Clear();
        RenderSection();
    }

    private void ShowTicket(DemoSupportTicket ticket)
    {
        var technical = ticket.TechnicalInfo is null
            ? "Техническая информация отсутствует."
            : $"Версия лаунчера: {ticket.TechnicalInfo.LauncherVersion}\nСборка: {ticket.TechnicalInfo.BuildType}\nWindows: {ticket.TechnicalInfo.WindowsVersion}\nЭкран: {ticket.TechnicalInfo.ScreenResolution}\nТема: {ticket.TechnicalInfo.Theme}\nДата: {ticket.TechnicalInfo.CapturedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss}";
        var files = ticket.Attachments.Count == 0
            ? "Вложений нет."
            : string.Join("\n", ticket.Attachments.Select(x => $"{x.FileName} · {x.Length:N0} байт · {x.RelativePath}"));
        var body = $"#{ticket.Id[..8]} · {ticket.Status}\n{ticket.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {ticket.Category}\n\n{ticket.Title}\n\nОписание:\n{ticket.Description}\n\nШаги:\n{string.Join("\n", ticket.ReproductionSteps.Select((step, index) => $"{index + 1}. {step}"))}\n\nОжидалось:\n{ticket.ExpectedResult}\n\nФактически:\n{ticket.ActualResult}\n\nЧастота: {ticket.Frequency}\nВлияние: {ticket.Impact}\n\nТехническая информация:\n{technical}\n\nВложения:\n{files}";
        context.ShowModal("Обращение " + ticket.Id[..8], body);
    }

    private void ConfigureInput(TextBox input)
    {
        input.Margin = new Thickness(0, 3, 0, 5);
        input.Padding = new Thickness(8, 6, 8, 6);
        input.Background = CardBrush;
        input.Foreground = Brushes.White;
        input.BorderBrush = LineBrush;
        input.BorderThickness = new Thickness(1);
        input.CaretBrush = Brushes.White;
    }

    private void OnAccountMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;
        var current = accountScroll.VerticalOffset;
        var target = ResponsiveMetrics.GetScrollTarget(current, e.Delta, accountScroll.ScrollableHeight);
        if (Math.Abs(target - current) > .1)
        {
            accountScroll.ScrollToVerticalOffset(target);
            e.Handled = true;
            return;
        }

        var parent = FindParentScrollViewer(accountScroll);
        if (parent is null || parent.ScrollableHeight <= 0) return;
        var parentTarget = ResponsiveMetrics.GetScrollTarget(parent.VerticalOffset, e.Delta, parent.ScrollableHeight);
        if (Math.Abs(parentTarget - parent.VerticalOffset) > .1)
        {
            parent.ScrollToVerticalOffset(parentTarget);
            e.Handled = true;
        }
    }

    private static ScrollViewer? FindParentScrollViewer(DependencyObject child)
    {
        var current = child;
        while (current is not null)
        {
            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
            if (current is ScrollViewer scroll) return scroll;
        }
        return null;
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        context.Notify(message);
    }
}
