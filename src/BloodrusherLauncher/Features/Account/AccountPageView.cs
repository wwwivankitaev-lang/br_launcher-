using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloodrusher.Application.Demo;

namespace BloodrusherLauncher;

public sealed class AccountPageView : UserControl
{
    private readonly LauncherPageContext context;
    private readonly IDemoLedgerService ledger;
    private readonly TextBox email = new();
    private readonly TextBox emailCode = new();
    private readonly TextBox phone = new();
    private readonly TextBox phoneCode = new();
    private TextBlock? status;
    private string? attachmentPath;

    public AccountPageView(LauncherPageContext context, IDemoLedgerService ledger)
    {
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        Build();
    }

    private TextBlock T(string value, double size = 13, bool bold = false)
        => context.Text(value, size, bold, "#FFF3EEF0", false, 1.4);
    private Button B(string label, RoutedEventHandler action) => context.Button(label, action, false);
    private Border Card(UIElement content) => context.Card(content, new Thickness(16), false, null, null, false);

    private void ConfigureInput(TextBox input)
    {
        input.Margin = new Thickness(0, 4, 0, 7);
        input.Padding = new Thickness(9, 7, 9, 7);
        input.Background = context.Brush("#FF211820");
        input.Foreground = Brushes.White;
        input.BorderBrush = context.LineBrush();
        input.BorderThickness = new Thickness(1);
        input.CaretBrush = Brushes.White;
        input.SelectionBrush = context.AccentBrush();
    }

    private void Build()
    {
        var root = new StackPanel { Margin = new Thickness(4) };
        root.Children.Add(T("Аккаунт и безопасность", 24, true));
        root.Children.Add(T("Локальный демонстрационный профиль. Пароли, коды и платёжные данные не отправляются.", 12));
        root.Children.Add(new Border { Height = 12, Background = Brushes.Transparent });

        var account = ledger.Current.Account;
        var summary = new StackPanel();
        summary.Children.Add(T("ПРОФИЛЬ", 10, true));
        summary.Children.Add(T(account.Email + (account.EmailVerified ? " · подтверждена" : " · не подтверждена"), 15, true));
        summary.Children.Add(T(account.Phone + (account.PhoneVerified ? " · подтверждён" : " · не подтверждён"), 12));
        summary.Children.Add(T(account.PasswordChangedAt is null ? "Пароль: демо-пароль ещё не менялся" :
            "Пароль изменён: " + account.PasswordChangedAt.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), 11));
        root.Children.Add(Card(summary));

        var password = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        password.Children.Add(T("Изменить пароль", 16, true));
        var newPassword = new PasswordBox { Margin = new Thickness(0, 5, 0, 5), Padding = new Thickness(8), Background = context.Brush("#FF211820"), Foreground = Brushes.White };
        var confirmPassword = new PasswordBox { Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(8), Background = context.Brush("#FF211820"), Foreground = Brushes.White };
        newPassword.ToolTip = "Новый пароль";
        confirmPassword.ToolTip = "Повторите пароль";
        password.Children.Add(newPassword);
        password.Children.Add(confirmPassword);
        password.Children.Add(B("Сохранить пароль", (_, _) =>
        {
            var result = ledger.ChangePassword(newPassword.Password, confirmPassword.Password);
            newPassword.Clear(); confirmPassword.Clear(); SetStatus(result.Message);
        }));
        root.Children.Add(Card(password));

        email.Text = account.Email; ConfigureInput(email);
        emailCode.Text = ""; emailCode.ToolTip = "Демо-код 246810"; ConfigureInput(emailCode);
        var emailPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        emailPanel.Children.Add(T("Электронная почта", 16, true));
        emailPanel.Children.Add(email);
        emailPanel.Children.Add(emailCode);
        emailPanel.Children.Add(B("Отправить демо-код", (_, _) => SetStatus(ledger.BeginEmailChange(email.Text).Message)));
        emailPanel.Children.Add(B("Подтвердить адрес", (_, _) => SetStatus(ledger.ConfirmEmailChange(emailCode.Text).Message)));
        root.Children.Add(Card(emailPanel));

        phone.Text = account.Phone; ConfigureInput(phone);
        phoneCode.Text = ""; phoneCode.ToolTip = "Демо-код 135790"; ConfigureInput(phoneCode);
        var phonePanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        phonePanel.Children.Add(T("Телефон", 16, true));
        phonePanel.Children.Add(phone);
        phonePanel.Children.Add(phoneCode);
        phonePanel.Children.Add(B("Отправить демо-SMS", (_, _) => SetStatus(ledger.BeginPhoneChange(phone.Text).Message)));
        phonePanel.Children.Add(B("Подтвердить номер", (_, _) => SetStatus(ledger.ConfirmPhoneChange(phoneCode.Text).Message)));
        root.Children.Add(Card(phonePanel));

        var security = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        security.Children.Add(T("Двухфакторная защита", 16, true));
        security.Children.Add(T(account.TwoFactorEnabled ? "2FA включена · демо-режим" : "2FA выключена", 12));
        security.Children.Add(B(account.TwoFactorEnabled ? "Выключить 2FA" : "Включить 2FA", (_, _) =>
        {
            var enable = !ledger.Current.Account.TwoFactorEnabled;
            var result = ledger.SetTwoFactor(enable);
            SetStatus(result.Message);
            if (enable && result.Succeeded)
                context.ShowModal("Коды восстановления", string.Join(Environment.NewLine, result.State.Account.RecoveryCodes));
        }));
        root.Children.Add(Card(security));

        var notifications = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var notificationRows = new System.Collections.Generic.List<(string Id, UIElement Element)>();
        var unreadOnly = false;
        notifications.Children.Add(T("Уведомления · непрочитанных: " + ledger.Current.Notifications.Count(x => !x.IsRead), 16, true));
        void ApplyNotificationFilter()
        {
            foreach (var row in notificationRows)
            {
                var current = ledger.Current.Notifications.FirstOrDefault(x => x.Id == row.Id);
                row.Element.Visibility = !unreadOnly || current is { IsRead: false } ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        var notificationActions = new StackPanel { Orientation = Orientation.Horizontal };
        notificationActions.Children.Add(B("Все", (_, _) => { unreadOnly = false; ApplyNotificationFilter(); }));
        notificationActions.Children.Add(B("Непрочитанные", (_, _) => { unreadOnly = true; ApplyNotificationFilter(); }));
        notificationActions.Children.Add(B("Отметить все прочитанными", (_, _) =>
        {
            SetStatus(ledger.MarkAllNotificationsRead().Message);
            ApplyNotificationFilter();
        }));
        notifications.Children.Add(notificationActions);
        foreach (var item in ledger.Current.Notifications.OrderByDescending(x => x.CreatedAt).Take(20))
        {
            var row = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
            row.Children.Add(T((item.IsRead ? "○ " : "● ") + item.Title, 12, true));
            row.Children.Add(T(item.Body, 11));
            row.Children.Add(B("Подробнее", (_, _) =>
            {
                context.ShowModal(item.Title, item.Body);
                if (!item.IsRead) SetStatus(ledger.MarkNotificationRead(item.Id).Message);
            }));
            var card = Card(row);
            notificationRows.Add((item.Id, card));
            notifications.Children.Add(card);
        }
        root.Children.Add(Card(notifications));

        var support = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        support.Children.Add(T("Поддержка", 16, true));
        var category = new TextBox { Text = "Техническая проблема" }; ConfigureInput(category);
        var description = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 88, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; ConfigureInput(description);
        var attachment = new TextBlock { Text = "Вложение не выбрано", Foreground = context.MutedBrush(), Margin = new Thickness(0, 4, 0, 5) };
        support.Children.Add(T("Категория: Техническая проблема · Платёж/магазин · Аккаунт · Предложение", 10));
        support.Children.Add(category);
        support.Children.Add(description);
        support.Children.Add(B("Выбрать вложение", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Выбрать файл для демо-обращения", CheckFileExists = true };
            if (dialog.ShowDialog() == true) { attachmentPath = dialog.FileName; attachment.Text = System.IO.Path.GetFileName(attachmentPath); }
        }));
        support.Children.Add(attachment);
        support.Children.Add(B("Создать обращение", (_, _) => SetStatus(ledger.CreateSupportTicket(category.Text, description.Text, attachmentPath).Message)));
        foreach (var ticket in ledger.Current.SupportTickets.Take(10))
            support.Children.Add(B($"{ticket.CreatedAt.ToLocalTime():dd.MM.yyyy} · {ticket.Category} · {ticket.Status}", (_, _) =>
                context.ShowModal("Обращение " + ticket.Id.Substring(0, 8), ticket.Description + (ticket.AttachmentName is null ? "" : Environment.NewLine + "Файл: " + ticket.AttachmentName))));
        root.Children.Add(Card(support));

        var sessions = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        sessions.Children.Add(T("Активность и сессии", 16, true));
        foreach (var session in ledger.Current.Sessions)
            sessions.Children.Add(T($"{session.Device} · {session.Location} · {(session.IsCurrent ? "текущая" : "активна")}", 11));
        sessions.Children.Add(B("Завершить другие сессии", (_, _) => SetStatus(ledger.LogoutOtherSessions().Message)));
        var history = ledger.Current.Activity.Take(25).ToArray();
        sessions.Children.Add(B("Журнал активности", (_, _) => context.ShowModal("Журнал активности", history.Length == 0 ?
            "Событий пока нет." : string.Join(Environment.NewLine, history.Select(x => $"{x.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm} · {x.Description}")))));
        root.Children.Add(Card(sessions));
        status = T(string.Empty, 12, true);
        status.Margin = new Thickness(0, 10, 0, 4);
        root.Children.Add(status);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }

    private void SetStatus(string message)
    {
        if (status is not null) status.Text = message;
        context.Notify(message);
    }
}
