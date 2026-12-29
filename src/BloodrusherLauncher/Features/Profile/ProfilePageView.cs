using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Bloodrusher.Application.Features;
using Bloodrusher.Application.Demo;

namespace BloodrusherLauncher;

/// <summary>Independent Profile visual tree composed from explicit page services.</summary>
public sealed class ProfilePageView : UserControl
{
    private readonly LauncherPageContext context;
    private readonly ProfilePageViewModel viewModel;
    private readonly IDemoLedgerService ledger;
    private readonly System.Collections.Generic.Dictionary<string, TextBlock> accountStatusLabels = new(StringComparer.Ordinal);

    public ProfilePageView(
        LauncherPageContext context,
        ProfilePageViewModel viewModel,
        FrameworkElement characterPreview,
        FrameworkElement characterControls,
        IDemoLedgerService ledger)
    {
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        this.ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        ArgumentNullException.ThrowIfNull(characterPreview);
        ArgumentNullException.ThrowIfNull(characterControls);
        DataContext = viewModel;
        Background = Brushes.Transparent;
        Content = Build(characterPreview, characterControls);
    }

    private Brush line => context.LineBrush();
    private TextBlock T(string text, double size = 13, bool bold = false, string color = "#FFF3EEF0", bool shadow = false, double lineHeightMultiplier = 1.4)
        => context.Text(text, size, bold, color, shadow, lineHeightMultiplier);
    private StackPanel S(params UIElement[] children) => context.CreateStack(children);
    private Border C(UIElement content, Thickness? padding = null, bool hover = true, Brush? idleBorder = null, Brush? hoverBorder = null, bool scaleOnHover = true)
        => context.Card(content, padding, hover, idleBorder, hoverBorder, scaleOnHover);
    private Button B(string text, RoutedEventHandler? action = null, bool compact = false)
        => context.Button(text, action, compact);
    private Grid TwoColumns(double left = 1, double right = 1) => context.TwoColumns(left, right);
    private UniformGrid ResponsiveGrid(int wide, int compact = 2, int narrow = 1) => context.ResponsiveGrid(wide, compact, narrow);

    public void RefreshAccountState()
    {
        var account = ledger.Current.Account;
        accountStatusLabels["Пароль"].Text = account.PasswordChangedAt is null ? "Не менялся" : "Изменён";
        accountStatusLabels["Электронная почта"].Text = account.EmailVerified ? "Подтверждена" : "Не подтверждена";
        accountStatusLabels["Телефон"].Text = account.PhoneVerified ? "Подтверждён" : "Не подтверждён";
        accountStatusLabels["Двухфакторная аутентификация"].Text = account.TwoFactorEnabled ? "Включена" : "Выключена";
    }

    private UIElement Build(FrameworkElement preview, FrameworkElement controls)
    {
        var columns = TwoColumns(1.08, .92);
        columns.Background = Brushes.Transparent;
        columns.Tag = "FillRemainingSpace";

        var character = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        character.Children.Add(T("ИГРОВОЙ ПЕРСОНАЖ", 9, false, "#FFB8ADB5"));
        character.Children.Add(preview);

        var characterHint = T("Зажмите левую кнопку мыши и перемещайте курсор, чтобы вращать персонажа", 9, false, "#FFB8ADB5");
        characterHint.TextWrapping = TextWrapping.Wrap;
        characterHint.HorizontalAlignment = HorizontalAlignment.Center;
        characterHint.Margin = new Thickness(8, 8, 8, 2);
        character.Children.Add(characterHint);
        character.Children.Add(controls);
        columns.Children.Add(new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12),
            Child = character
        });

        var right = S(T("Статистика персонажа", 15, true));
        var statGrid = ResponsiveGrid(2, 2, 1);
        foreach (var st in new[] { ("Время в игре", "127 ч. 34 мин."), ("Дни на сервере", "48 дней"),
            ("Достижения", "24 / 68"), ("Уровень", "42") })
            statGrid.Children.Add(C(S(T(st.Item1, 9, false, "#FFB8ADB5"), T(st.Item2, 15, true)), new Thickness(9)));
        right.Children.Add(statGrid);

        var account = ledger.Current.Account;
        var security = S(T("Аккаунт и безопасность", 15, true),
            T("Управление доступом и защитой учётной записи", 9, false, "#FFB8ADB5"));
        foreach (var item in new[] { ("Пароль", "Изменение пароля аккаунта", account.PasswordChangedAt is null ? "Не менялся" : "Изменён"),
            ("Электронная почта", account.Email, account.EmailVerified ? "Подтверждена" : "Не подтверждена"),
            ("Телефон", account.Phone, account.PhoneVerified ? "Подтверждён" : "Не подтверждён"),
            ("Двухфакторная аутентификация", "Дополнительная защита аккаунта", account.TwoFactorEnabled ? "Включена" : "Выключена") })
        {
            var rowContent = new Grid { Margin = new Thickness(2, 5, 2, 5) };
            rowContent.ColumnDefinitions.Add(new ColumnDefinition());
            rowContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labels = S(T(item.Item1, 11, true), T(item.Item2, 9, false, "#FFB8ADB5"));
            Grid.SetColumn(labels, 0);
            rowContent.Children.Add(labels);
            var state = T(item.Item3, 9, true,
                item.Item3 == "Настроено" ? "#FF69D889" : "#FFB8ADB5");
            state.VerticalAlignment = VerticalAlignment.Center;
            accountStatusLabels[item.Item1] = state;
            Grid.SetColumn(state, 1);
            rowContent.Children.Add(state);

            var rowButton = B("", (_, _) => context.Navigate("Аккаунт"), true);
            rowButton.Content = rowContent;
            rowButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            rowButton.Padding = new Thickness(10, 5, 10, 5);
            rowButton.Margin = new Thickness(0, 3, 0, 0);
            rowButton.MinHeight = 48;
            rowButton.BorderBrush = line;
            rowButton.BorderThickness = new Thickness(1);
            security.Children.Add(rowButton);
        }
        right.Children.Add(C(security, new Thickness(10)));
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);
        return columns;
    }


}
