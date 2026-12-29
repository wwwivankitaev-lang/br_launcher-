using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BloodrusherLauncher;

/// <summary>
/// Authentication entry screen. The current implementation is deliberately a
/// client-side preview: it never stores credentials and does not claim to
/// authenticate against a server.
/// </summary>
public sealed class AuthWindow : Window
{
    private readonly Brush background;
    private readonly Brush panel;
    private readonly Brush border;
    private readonly Brush accent;
    private readonly Brush foreground = Brush("#FFF4F2F2");
    private readonly Brush muted = Brush("#FFA9A5AA");
    private readonly Grid content = new();
    private TextBlock message = new();
    private string currentPage = "login";
    private TextBox? login;
    private TextBox? email;
    private PasswordBox? password;
    private PasswordBox? confirmPassword;
    private TextBox? recoveryCode;

    public AuthWindow(string theme)
    {
        var normalized = (theme ?? string.Empty).ToLowerInvariant();
        accent = normalized.Contains("миф") || normalized.Contains("myth")
            ? Brush("#FF9A72E8")
            : normalized.Contains("тём") || normalized.Contains("тем") || normalized.Contains("dark")
                ? Brush("#FF777D8B")
                : Brush("#FFE04450");
        background = Brush("#FF0B0B11");
        panel = Brush("#FF17171F");
        border = Brush("#FF34313B");

        Title = "Bloodrusher — Авторизация";
        Width = 900;
        Height = 600;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = background;
        Foreground = foreground;
        FontFamily = new FontFamily("Segoe UI");
        ShowInTaskbar = true;

        BuildShell();
        ShowLogin();
    }

    private void BuildShell()
    {
        var root = new Grid { Background = background };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        root.RowDefinitions.Add(new RowDefinition());
        var titleBar = new Grid { Background = Brush("#FF101017") };
        titleBar.ColumnDefinitions.Add(new ColumnDefinition());
        titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        var brand = new TextBlock
        {
            Text = "◢  BLOODRUSHER",
            Foreground = accent,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 0, 0)
        };
        titleBar.Children.Add(brand);
        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var minimize = TitleButton("—", () => WindowState = WindowState.Minimized);
        var close = TitleButton("×", Close);
        windowButtons.Children.Add(minimize);
        windowButtons.Children.Add(close);
        Grid.SetColumn(windowButtons, 1);
        titleBar.Children.Add(windowButtons);
        root.Children.Add(titleBar);

        content.Margin = new Thickness(26, 22, 26, 24);
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Content = root;
    }

    private Button TitleButton(string label, Action action)
    {
        var button = new Button
        {
            Content = label,
            Width = 42,
            Height = 36,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = foreground,
            BorderThickness = new Thickness(0),
            FontSize = 16,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private void ShowLogin()
    {
        currentPage = "login";
        content.Children.Clear();
        login = null;
        password = null;
        email = null;
        confirmPassword = null;
        recoveryCode = null;

        var form = CreateForm("ВХОД В АККАУНТ", "Войдите, чтобы продолжить в Bloodrusher");
        login = AddTextField(form, "Логин", "Введите логин");
        var passwordRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        passwordRow.ColumnDefinitions.Add(new ColumnDefinition());
        passwordRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var passwordLabel = Label("Пароль");
        passwordRow.Children.Add(passwordLabel);
        var forgot = LinkButton("Забыли пароль?", ShowRecovery);
        Grid.SetColumn(forgot, 1);
        passwordRow.Children.Add(forgot);
        form.Children.Add(passwordRow);
        password = AddPasswordField(form, "Введите пароль");
        form.Children.Add(PrimaryButton("ВОЙТИ", () =>
        {
            if (string.IsNullOrWhiteSpace(login?.Text) || string.IsNullOrEmpty(password?.Password))
            {
                SetMessage("Введите логин и пароль.", true);
                return;
            }

            SetMessage("Демонстрационный режим: серверная проверка аккаунта ещё не подключена.", false);
            DialogResult = true;
        }));
        form.Children.Add(CenterLine("Ещё нет аккаунта? ", "Регистрация", ShowRegistration));
        form.Children.Add(DemoNotice());
        SetMessage(string.Empty, false);
    }

    private void ShowRegistration()
    {
        currentPage = "register";
        content.Children.Clear();
        var form = CreateForm("СОЗДАНИЕ АККАУНТА", "Зарегистрируйте аккаунт Bloodrusher");
        login = AddTextField(form, "Логин", "Придумайте логин");
        email = AddTextField(form, "Электронная почта", "name@example.com");
        password = AddPasswordField(form, "Придумайте пароль");
        confirmPassword = AddPasswordField(form, "Повторите пароль");
        form.Children.Add(PrimaryButton("СОЗДАТЬ АККАУНТ", () =>
        {
            if (string.IsNullOrWhiteSpace(login?.Text) ||
                string.IsNullOrWhiteSpace(email?.Text) ||
                string.IsNullOrEmpty(password?.Password) ||
                string.IsNullOrEmpty(confirmPassword?.Password))
            {
                SetMessage("Заполните все поля.", true);
                return;
            }
            if (!email.Text.Contains('@') || !email.Text.Contains('.'))
            {
                SetMessage("Проверьте адрес электронной почты.", true);
                return;
            }
            if (password.Password.Length < 8)
            {
                SetMessage("Пароль должен содержать не менее 8 символов.", true);
                return;
            }
            if (password.Password != confirmPassword.Password)
            {
                SetMessage("Пароли не совпадают.", true);
                return;
            }
            SetMessage("Форма проверена. Создание аккаунта станет доступно после подключения сервера.", true);
        }));
        form.Children.Add(CenterLine("Уже есть аккаунт? ", "Войти", ShowLogin));
        form.Children.Add(DemoNotice());
    }

    private void ShowRecovery()
    {
        currentPage = "recovery";
        content.Children.Clear();
        var form = CreateForm("ВОССТАНОВЛЕНИЕ ПАРОЛЯ", "Восстановите доступ к аккаунту Bloodrusher");
        email = AddTextField(form, "Электронная почта", "name@example.com");
        recoveryCode = AddTextField(form, "Код подтверждения", "Введите код из письма");
        password = AddPasswordField(form, "Новый пароль");
        confirmPassword = AddPasswordField(form, "Повторите новый пароль");
        form.Children.Add(PrimaryButton("СБРОСИТЬ ПАРОЛЬ", () =>
        {
            if (string.IsNullOrWhiteSpace(email?.Text) || !email.Text.Contains('@') || !email.Text.Contains('.'))
            {
                SetMessage("Введите корректный адрес электронной почты.", true);
                return;
            }
            if (string.IsNullOrWhiteSpace(recoveryCode?.Text))
            {
                SetMessage("Введите код подтверждения из письма.", true);
                return;
            }
            if (string.IsNullOrEmpty(password?.Password) || password.Password.Length < 8)
            {
                SetMessage("Новый пароль должен содержать не менее 8 символов.", true);
                return;
            }
            if (password.Password != confirmPassword?.Password)
            {
                SetMessage("Пароли не совпадают.", true);
                return;
            }
            SetMessage("Форма заполнена. Проверка кода и смена пароля станут доступны после подключения сервера и почтового сервиса.", false);
        }));
        form.Children.Add(PrimaryButton("ОТПРАВИТЬ КОД ПОВТОРНО", () =>
        {
            if (string.IsNullOrWhiteSpace(email?.Text) || !email.Text.Contains('@') || !email.Text.Contains('.'))
                SetMessage("Сначала введите корректный адрес электронной почты.", true);
            else
                SetMessage("Отправка письма станет доступна после подключения почтового сервиса.", false);
        }));
        form.Children.Add(CenterLine("Вспомнили пароль? ", "Вернуться ко входу", ShowLogin));
        form.Children.Add(DemoNotice());
    }

    private StackPanel CreateForm(string heading, string subtitle)
    {
        var wrapper = new Grid();
        wrapper.Children.Add(new Border
        {
            Background = Brush("#17171F"),
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(38, 28, 38, 26),
            MaxWidth = 470,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel()
        });
        var card = (StackPanel)((Border)wrapper.Children[0]).Child;
        card.Children.Add(new TextBlock
        {
            Text = "BLOODRUSHER",
            Foreground = foreground,
            FontSize = 34,
            FontWeight = FontWeights.Light,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        });
        card.Children.Add(new TextBlock
        {
            Text = "LAUNCHER",
            Foreground = accent,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 22)
        });
        card.Children.Add(new TextBlock
        {
            Text = heading,
            Foreground = foreground,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        card.Children.Add(new TextBlock
        {
            Text = subtitle,
            Foreground = muted,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 22)
        });
        // Each page gets its own message element. Reusing the previous page's
        // TextBlock causes WPF to throw because it is still logically parented
        // to the old form when the recovery page is opened.
        message = new TextBlock
        {
            Text = string.Empty,
            Foreground = Brush("#FFFF7D85"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        };
        card.Children.Add(message);
        wrapper.Tag = card;
        content.Children.Add(wrapper);
        return card;
    }

    private TextBox AddTextField(Panel form, string label, string placeholder)
    {
        form.Children.Add(Label(label));
        var input = new TextBox
        {
            Height = 40,
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 6, 0, 13),
            Background = Brush("#FF202029"),
            Foreground = foreground,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            FontSize = 13,
            CaretBrush = accent,
            ToolTip = placeholder
        };
        form.Children.Add(input);
        return input;
    }

    private PasswordBox AddPasswordField(Panel form, string placeholder)
    {
        var input = new PasswordBox
        {
            Height = 40,
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 6, 0, 13),
            Background = Brush("#FF202029"),
            Foreground = foreground,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            FontSize = 13,
            ToolTip = placeholder
        };
        form.Children.Add(input);
        return input;
    }

    private TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = foreground,
        FontSize = 12,
        FontWeight = FontWeights.Medium
    };

    private Button PrimaryButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Height = 46,
            Margin = new Thickness(0, 10, 0, 16),
            Background = accent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private UIElement CenterLine(string prefix, string link, Action action)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 12)
        };
        panel.Children.Add(new TextBlock
        {
            Text = prefix,
            Foreground = muted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(LinkButton(link, action));
        return panel;
    }

    private Button LinkButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Background = Brushes.Transparent,
            Foreground = Brush("#FF78B9F5"),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2),
            FontSize = 11,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private UIElement DemoNotice()
    {
        var notice = new Border
        {
            Background = Brush("#221F2029"),
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 8, 0, 0),
            Child = new TextBlock
            {
                Text = "Предварительный интерфейс. Регистрация, проверка пароля и отправка писем заработают после подключения серверной части.",
                Foreground = muted,
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            }
        };
        return notice;
    }

    private void SetMessage(string text, bool isError)
    {
        message.Text = text;
        message.Foreground = isError ? Brush("#FFFF7D85") : Brush("#FFB8C6D8");
    }

    private static SolidColorBrush Brush(string value)
        => new((Color)ColorConverter.ConvertFromString(value)!);
}
