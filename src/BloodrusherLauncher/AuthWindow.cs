using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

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
    private readonly string themeName;
    private readonly Grid content = new();
    private Grid? shellRoot;
    private TextBlock message = new();
    private string currentPage = "login";
    private TextBox? login;
    private TextBox? phone;
    private PasswordBox? password;
    private PasswordBox? confirmPassword;
    private DispatcherTimer? callTimer;
    private int callSecondsRemaining;
    private string? pendingLogin;
    private string? pendingPhone;
    private string? pendingPassword;

    public AuthWindow(string theme)
    {
        themeName = theme ?? string.Empty;
        var normalized = themeName.ToLowerInvariant();
        accent = normalized.Contains("миф") || normalized.Contains("myth")
            ? Brush("#FF9A72E8")
            : normalized.Contains("тём") || normalized.Contains("тем") || normalized.Contains("dark")
                ? Brush("#FF777D8B")
                : Brush("#FFE04450");
        background = Brush("#FF0B0B11");
        panel = Brush("#FF17171F");
        border = Brush("#FF34313B");

        Title = "Bloodrusher — Авторизация";
        Width = 780;
        Height = 820;
        MinWidth = 780;
        MinHeight = 820;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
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
        shellRoot = root;
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        root.RowDefinitions.Add(new RowDefinition());
        var titleBar = new Grid { Background = Brush("#FF101017") };
        titleBar.ColumnDefinitions.Add(new ColumnDefinition());
        titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { ToggleMaximize(); return; }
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
        var maximize = TitleButton("□", ToggleMaximize);
        maximize.ToolTip = "Развернуть / восстановить";
        var close = TitleButton("×", Close);
        windowButtons.Children.Add(minimize);
        windowButtons.Children.Add(maximize);
        windowButtons.Children.Add(close);
        Grid.SetColumn(windowButtons, 1);
        titleBar.Children.Add(windowButtons);
        root.Children.Add(titleBar);

        content.Margin = new Thickness(24, 12, 24, 14);
        content.VerticalAlignment = VerticalAlignment.Center;
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetRow(content, 1);
        root.Children.Add(content);
        Content = root;
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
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
        phone = null;
        confirmPassword = null;
        StopCallTimer();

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
        password = AddPasswordField(form, "Пароль", "Введите пароль", showLabel: false);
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
        var captcha = new CraftingCaptchaWindow(GetThemeName()) { Owner = this };
        if (captcha.ShowDialog() != true) return;
        ShowCaptchaSuccessTransition(ShowRegistrationForm);
    }

    private string GetThemeName() => themeName;

    private void ShowCaptchaSuccessTransition(Action continueAction)
    {
        if (shellRoot is null)
        {
            continueAction();
            return;
        }

        // Blur the current authentication screen and place a crisp success
        // message above it. Continue to the requested form after 500 ms.
        content.Effect = new BlurEffect { Radius = 12, KernelType = KernelType.Gaussian };
        var overlay = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(150, 5, 5, 10)),
            IsHitTestVisible = true
        };
        var successCard = new Border
        {
            Background = Brush("#F21A1A23"),
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(34, 24, 34, 24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = "✓",
                        Foreground = accent,
                        FontSize = 42,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 8)
                    },
                    new TextBlock
                    {
                        Text = "КАПЧА ПРОЙДЕНА",
                        Foreground = foreground,
                        FontSize = 18,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                }
            }
        };
        overlay.Children.Add(successCard);
        shellRoot.Children.Add(overlay);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            shellRoot.Children.Remove(overlay);
            content.Effect = null;
            continueAction();
        };
        timer.Start();
    }

    private void ShowRegistrationForm()
    {
        StopCallTimer();
        currentPage = "register";
        content.Children.Clear();
        var form = CreateForm("СОЗДАНИЕ АККАУНТА", "Зарегистрируйте аккаунт Bloodrusher");
        phone = AddTextField(form, "Номер телефона", "+7 900 000-00-00");
        login = AddTextField(form, "Логин", "Придумайте логин");
        password = AddPasswordField(form, "Пароль", "Придумайте пароль");
        confirmPassword = AddPasswordField(form, "Повторите пароль", "Повторите пароль");
        form.Children.Add(PrimaryButton("ЗАРЕГИСТРИРОВАТЬСЯ", () =>
        {
            if (!IsValidPhone(phone?.Text))
            {
                SetMessage("Введите корректный номер телефона.", true);
                return;
            }
            if (string.IsNullOrWhiteSpace(login?.Text))
            {
                SetMessage("Придумайте логин.", true);
                return;
            }
            if (string.IsNullOrEmpty(password?.Password) || password.Password.Length < 8)
            {
                SetMessage("Пароль должен содержать не менее 8 символов.", true);
                return;
            }
            if (password.Password != confirmPassword?.Password)
            {
                SetMessage("Пароли не совпадают.", true);
                return;
            }

            pendingPhone = NormalizePhone(phone!.Text);
            pendingLogin = login!.Text.Trim();
            pendingPassword = password!.Password;
            ShowCallWaiting(isRegistration: true);
        }));
        form.Children.Add(CenterLine("Уже есть аккаунт? ", "Войти", ShowLogin));
        form.Children.Add(DemoNotice());
    }

    private void ShowRecovery()
    {
        var captcha = new CraftingCaptchaWindow(GetThemeName()) { Owner = this };
        if (captcha.ShowDialog() != true) return;
        ShowCaptchaSuccessTransition(ShowRecoveryForm);
    }

    private void ShowRecoveryForm()
    {
        StopCallTimer();
        currentPage = "recovery";
        content.Children.Clear();
        var form = CreateForm("ВОССТАНОВЛЕНИЕ ДОСТУПА", "Подтвердите номер телефона, привязанный к аккаунту");
        phone = AddTextField(form, "Номер телефона", "+7 900 000-00-00");
        form.Children.Add(PrimaryButton("ПРОДОЛЖИТЬ", () =>
        {
            if (!IsValidPhone(phone?.Text))
            {
                SetMessage("Введите корректный номер телефона.", true);
                return;
            }

            pendingPhone = NormalizePhone(phone!.Text);
            ShowCallWaiting(isRegistration: false);
        }));
        form.Children.Add(CenterLine("Вспомнили пароль? ", "Вернуться ко входу", ShowLogin));
        form.Children.Add(DemoNotice());
    }

    private void ShowCallWaiting(bool isRegistration)
    {
        StopCallTimer();
        currentPage = isRegistration ? "register-call" : "recovery-call";
        content.Children.Clear();

        var form = CreateForm(
            isRegistration ? "ПОДТВЕРЖДЕНИЕ РЕГИСТРАЦИИ" : "ВОССТАНОВЛЕНИЕ ДОСТУПА",
            "Подтвердите владение номером телефона");
        form.Children.Add(new TextBlock
        {
            Text = "Для завершения позвоните с указанного номера на номер ниже.\nЗвонок бесплатный.",
            Foreground = foreground,
            FontSize = 13,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16)
        });
        var destination = new TextBlock
        {
            Text = "Номер для звонка появится после подключения SMS.RU",
            Foreground = accent,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12)
        };
        form.Children.Add(destination);

        var timerText = new TextBlock
        {
            Text = "Ожидание подтверждения: 05:00",
            Foreground = foreground,
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 10)
        };
        form.Children.Add(timerText);
        var status = new TextBlock
        {
            Text = "Ожидаем подтверждение звонка…",
            Foreground = muted,
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        form.Children.Add(status);
        form.Children.Add(SecondaryButton("ОТМЕНИТЬ", () =>
        {
            StopCallTimer();
            if (isRegistration) ShowRegistration(); else ShowRecovery();
        }));
        form.Children.Add(DemoNotice());

        callSecondsRemaining = 300;
        callTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        callTimer.Tick += (_, _) =>
        {
            callSecondsRemaining--;
            timerText.Text = $"Ожидание подтверждения: {callSecondsRemaining / 60:00}:{callSecondsRemaining % 60:00}";
            if (callSecondsRemaining <= 0)
            {
                StopCallTimer();
                status.Text = "Время ожидания истекло. Попробуйте начать подтверждение заново.";
                status.Foreground = Brush("#FFFF7D85");
            }
        };
        callTimer.Start();
    }

    // Called by the future SMS.RU verification flow only after the server
    // confirms the caller ID. The client must never mark a call as verified itself.
    private void OnCallVerificationSucceeded(bool isRegistration)
    {
        StopCallTimer();
        if (isRegistration)
        {
            DialogResult = true;
            return;
        }

        ShowRecoveryChoice();
    }

    private void ShowRecoveryChoice()
    {
        currentPage = "recovery-choice";
        content.Children.Clear();
        var form = CreateForm("НОМЕР ПОДТВЕРЖДЁН", "Выберите, что хотите сделать с аккаунтом");
        form.Children.Add(PrimaryButton("ВОЙТИ", () =>
        {
            DialogResult = true;
        }));
        form.Children.Add(SecondaryButton("СМЕНИТЬ ПАРОЛЬ", ShowChangePassword));
    }

    private void ShowChangePassword()
    {
        currentPage = "change-password";
        content.Children.Clear();
        var form = CreateForm("СМЕНА ПАРОЛЯ", "Придумайте новый пароль для аккаунта");
        password = AddPasswordField(form, "Новый пароль", "Введите новый пароль");
        confirmPassword = AddPasswordField(form, "Повторите новый пароль", "Повторите новый пароль");
        form.Children.Add(PrimaryButton("ПОДТВЕРДИТЬ", () =>
        {
            if (string.IsNullOrEmpty(password?.Password) || password.Password.Length < 8)
            {
                SetMessage("Пароль должен содержать не менее 8 символов.", true);
                return;
            }
            if (password.Password != confirmPassword?.Password)
            {
                SetMessage("Пароли не совпадают.", true);
                return;
            }

            // Password update and session creation will be performed by the backend.
            SetMessage("Интерфейс готов. Для сохранения пароля требуется подключение серверной части.", false);
        }));
    }

    private void StopCallTimer()
    {
        if (callTimer is null) return;
        callTimer.Stop();
        callTimer = null;
    }

    private static bool IsValidPhone(string? value)
    {
        var input = (value ?? string.Empty).Trim();
        var digits = new string(input.Where(char.IsDigit).ToArray());
        return input.Length > 0 &&
               input.All(ch => char.IsDigit(ch) || ch is '+' or '-' or '(' or ')' or ' ') &&
               digits.Length >= 10 && digits.Length <= 15;
    }

    private static string NormalizePhone(string value)
        => "+" + new string(value.Where(char.IsDigit).ToArray());

    private StackPanel CreateForm(string heading, string subtitle)
    {
        var wrapper = new Grid();
        wrapper.Children.Add(new Border
        {
            Background = Brush("#17171F"),
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(34, 20, 34, 18),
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
            FontSize = 30,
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
            Height = 38,
            Padding = new Thickness(11, 7, 11, 7),
            Margin = new Thickness(0, 4, 0, 9),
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

    private PasswordBox AddPasswordField(Panel form, string label, string placeholder, bool showLabel = true)
    {
        if (showLabel) form.Children.Add(Label(label));
        var input = new PasswordBox
        {
            Height = 38,
            Padding = new Thickness(11, 7, 11, 7),
            Margin = new Thickness(0, 4, 0, 9),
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

    private Button SecondaryButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Height = 38,
            Margin = new Thickness(0, 5, 0, 4),
            Background = Brush("#FF24242E"),
            Foreground = foreground,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private Button PrimaryButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Height = 42,
            Margin = new Thickness(0, 7, 0, 10),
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
                Text = "Предварительный интерфейс. Проверка звонка и операции с аккаунтом заработают после подключения серверной части SMS.RU.",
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
