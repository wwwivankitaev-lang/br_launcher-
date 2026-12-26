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

    private TextBox Input(string placeholder)
    {
        var input = new TextBox
        {
            Text = placeholder,
            Margin = new Thickness(0, 4, 0, 7),
            Padding = new Thickness(9, 7, 9, 7),
            Background = context.Brush("#FF211820"),
            Foreground = Brushes.White,
            BorderBrush = context.LineBrush(),
            BorderThickness = new Thickness(1),
            CaretBrush = Brushes.White,
            SelectionBrush = context.AccentBrush()
        };
        input.GotKeyboardFocus += (_, _) => { if (input.Text == placeholder) input.Clear(); };
        return input;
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
            var result = ledger is DemoLedgerService service
                ? service.ChangePassword(newPassword.Password, confirmPassword.Password)
                : DemoOperationResult.Failure("Сервис аккаунта недоступен.", ledger.Current);
            newPassword.Clear(); confirmPassword.Clear(); SetStatus(result.Message);
        }));
        root.Children.Add(Card(password));

        email.Text = account.Email;
        emailCode.Text = "Код из письма";
        var emailPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        emailPanel.Children.Add(T("Электронная почта", 16, true));
        emailPanel.Children.Add(email);
        emailPanel.Children.Add(emailCode);
        emailPanel.Children.Add(B("Отправить демо-код", (_, _) => SetStatus(ledger is DemoLedgerService service
            ? service.BeginEmailChange(email.Text).Message : "Сервис недоступен.")));
        emailPanel.Children.Add(B("Подтвердить адрес", (_, _) => SetStatus(ledger is DemoLedgerService service
            ? service.ConfirmEmailChange(emailCode.Text).Message : "Сервис недоступен.")));
        root.Children.Add(Card(emailPanel));

        phone.Text = account.Phone;
        phoneCode.Text = "Код из SMS";
        var phonePanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        phonePanel.Children.Add(T("Телефон", 16, true));
        phonePanel.Children.Add(phone);
        phonePanel.Children.Add(phoneCode);
        phonePanel.Children.Add(B("Отправить демо-SMS", (_, _) => SetStatus(ledger is DemoLedgerService service
            ? service.BeginPhoneChange(phone.Text).Message : "Сервис недоступен.")));
        phonePanel.Children.Add(B("Подтвердить номер", (_, _) => SetStatus(ledger is DemoLedgerService service
            ? service.ConfirmPhoneChange(phoneCode.Text).Message : "Сервис недоступен.")));
        root.Children.Add(Card(phonePanel));

        var security = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        security.Children.Add(T("Двухфакторная защита", 16, true));
        security.Children.Add(T(account.TwoFactorEnabled ? "2FA включена · демо-режим" : "2FA выключена", 12));
        security.Children.Add(B(account.TwoFactorEnabled ? "Выключить 2FA" : "Включить 2FA", (_, _) =>
        {
            if (ledger is not DemoLedgerService service) { SetStatus("Сервис недоступен."); return; }
            var enable = !ledger.Current.Account.TwoFactorEnabled;
            var result = service.SetTwoFactor(enable);
            SetStatus(result.Message);
            if (enable && result.Succeeded)
                context.ShowModal("Коды восстановления", string.Join(Environment.NewLine, result.State.Account.RecoveryCodes));
        }));
        root.Children.Add(Card(security));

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
