using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Bloodrusher.Core.Crafting;

namespace BloodrusherLauncher;

/// <summary>
/// Minecraft-style crafting CAPTCHA. The local verifier is a UI prototype only;
/// production challenges must be generated and validated by a server.
/// </summary>
internal sealed class CraftingCaptchaWindow : Window
{
    private static readonly Color PanelTop = Color.FromRgb(198, 180, 145);
    private static readonly Color PanelBottom = Color.FromRgb(142, 119, 88);
    private static readonly Color SlotDark = Color.FromRgb(55, 48, 39);
    private static readonly Color SlotLight = Color.FromRgb(116, 101, 80);
    private static readonly (string Id, string Name)[] Targets =
    {
        ("minecraft:torch", "Факел (4 шт.)"),
        ("minecraft:bread", "Хлеб"),
        ("minecraft:bucket", "Ведро"),
        ("minecraft:oak_boat", "Дубовая лодка"),
        ("minecraft:wooden_pickaxe", "Деревянная кирка"),
        ("minecraft:wooden_axe", "Деревянный топор")
    };
    private InventoryState inventory = new();
    private readonly CraftingEngine engine = new(CaptchaRecipeCatalog.Create());
    private readonly CaptchaChallengeGenerator generator = new();
    private readonly Button[] playerSlots = new Button[36];
    private readonly Button[] craftingSlots = new Button[9];
    private readonly Button resultSlot = CreateSlot(64);
    private readonly TextBlock status = new();
    private readonly TextBlock targetTitle = new();
    private readonly string theme;
    private CaptchaChallenge challenge = null!;
    private RecipeMatch? currentMatch;
    private bool completed;
    private readonly Canvas cursorLayer = new() { IsHitTestVisible = false };
    private readonly Grid cursorItemVisual = new() { Width = 48, Height = 48, Visibility = Visibility.Collapsed };
    private bool rightDragDistributing;
    private readonly HashSet<int> rightDragCraftingSlots = new();

    public CraftingCaptchaWindow(string theme)
    {
        this.theme = theme ?? string.Empty;
        Title = "Bloodrusher — Minecraft Crafting CAPTCHA";
        Width = 900;
        Height = 760;
        MinWidth = 900;
        MinHeight = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.FromRgb(24, 21, 18));
        FontFamily = new FontFamily("Segoe UI");

        var root = new Grid { Margin = new Thickness(22) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = "BLOODRUSHER  /  CRAFTING CHALLENGE",
            Foreground = Brush("#FFFFDFA1"),
            FontSize = 13,
            FontWeight = FontWeights.Black,
            VerticalAlignment = VerticalAlignment.Center
        });
        var close = PixelButton("✕", () => { DialogResult = false; Close(); }, 38);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);

        var instruction = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(58, 48, 37)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(133, 111, 77)),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 14),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "ЗАДАНИЕ: СОЗДАЙ ПРЕДМЕТ", Foreground = Brush("#FFFFDFA1"), FontSize = 11, FontWeight = FontWeights.Bold },
                    targetTitle
                }
            }
        };
        targetTitle.Foreground = Brushes.White;
        targetTitle.FontSize = 19;
        targetTitle.FontWeight = FontWeights.Bold;
        targetTitle.Margin = new Thickness(0, 3, 0, 0);
        Grid.SetRow(instruction, 1);
        root.Children.Add(instruction);

        var game = new Grid();
        game.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        game.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Crafting row: 3x3 grid, arrow and result slot. No extra slot beneath the arrow.
        var craftPanel = MakePanel();
        craftPanel.HorizontalAlignment = HorizontalAlignment.Left;
        craftPanel.Margin = new Thickness(0, 0, 0, 18);
        var craftStack = new StackPanel();
        craftStack.Children.Add(SectionLabel("СОЗДАНИЕ ПРЕДМЕТА"));
        var craftArea = new Grid { Margin = new Thickness(4, 8, 4, 4) };
        craftArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        craftArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        craftArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        var craftGrid = new UniformGrid { Rows = 3, Columns = 3 };
        for (var i = 0; i < 9; i++)
        {
            var slot = CreateSlot(56);
            craftingSlots[i] = slot;
            slot.Tag = i;
            var index = i;
            slot.Click += (_, e) => OnCraftingSlotClick(index, e);
            slot.MouseEnter += (_, _) => { if (rightDragDistributing && Mouse.RightButton == MouseButtonState.Pressed) rightDragCraftingSlots.Add(index); };
            slot.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; if (!rightDragDistributing) { inventory.RightClickCraftingSlot(index); RefreshAll(); } };
            craftGrid.Children.Add(slot);
        }
        craftArea.Children.Add(craftGrid);
        var arrow = new TextBlock
        {
            Text = "➜",
            FontSize = 34,
            Foreground = Brush("#FFE7D2AA"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetColumn(arrow, 1);
        craftArea.Children.Add(arrow);
        resultSlot.Margin = new Thickness(2, 0, 2, 0);
        resultSlot.VerticalAlignment = VerticalAlignment.Center;
        resultSlot.HorizontalAlignment = HorizontalAlignment.Center;
        resultSlot.Click += (_, _) => TakeResult();
        Grid.SetColumn(resultSlot, 2);
        craftArea.Children.Add(resultSlot);
        craftStack.Children.Add(craftArea);
        craftPanel.Child = craftStack;
        Grid.SetRow(craftPanel, 0);
        game.Children.Add(craftPanel);

        // Player inventory is placed directly below the crafting area.
        var inventoryPanel = MakePanel();
        var inventoryStack = new StackPanel();
        inventoryStack.Children.Add(SectionLabel("ИНВЕНТАРЬ"));
        var mainInventory = new UniformGrid { Rows = 3, Columns = 9, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 9; i < 36; i++)
        {
            var slot = CreateSlot();
            playerSlots[i] = slot;
            var index = i;
            slot.Click += (_, _) => OnPlayerSlotClick(index);
            slot.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; inventory.RightClickPlayerSlot(index); RefreshAll(); };
            mainInventory.Children.Add(slot);
        }
        inventoryStack.Children.Add(mainInventory);
        inventoryStack.Children.Add(new Border { Height = 10, Background = Brushes.Transparent });
        var hotbar = new UniformGrid { Rows = 1, Columns = 9, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < 9; i++)
        {
            var slot = CreateSlot();
            playerSlots[i] = slot;
            var index = i;
            slot.Click += (_, _) => OnPlayerSlotClick(index);
            slot.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; inventory.RightClickPlayerSlot(index); RefreshAll(); };
            hotbar.Children.Add(slot);
        }
        inventoryStack.Children.Add(hotbar);
        inventoryStack.Children.Add(new TextBlock
        {
            Text = "ЛКМ — взять / положить   •   ПКМ — половина / один предмет   •   Shift + клик — быстро переместить",
            Foreground = Brush("#FFD0C0A7"),
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 10, 2, 0)
        });
        inventoryPanel.Child = inventoryStack;
        Grid.SetRow(inventoryPanel, 1);
        game.Children.Add(inventoryPanel);

        Grid.SetRow(game, 2);
        root.Children.Add(game);

        var footer = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        status.Text = "Собери предмет по рецептам Minecraft.";
        status.Foreground = Brush("#FFFFDFA1");
        status.FontSize = 11;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.TextWrapping = TextWrapping.Wrap;
        footer.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(PixelButton("СБРОСИТЬ", NewChallenge, 112));
        actions.Children.Add(PixelButton("ОТМЕНА", () => { DialogResult = false; Close(); }, 92));
        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        // A non-interactive overlay renders the held stack under the actual mouse cursor.
        cursorLayer.Children.Add(cursorItemVisual);
        Grid.SetRowSpan(cursorLayer, 4);
        Panel.SetZIndex(cursorLayer, 1000);
        root.Children.Add(cursorLayer);
        MouseMove += (_, e) => UpdateCursorVisual(e.GetPosition(root));
        PreviewMouseRightButtonDown += (_, e) =>
        {
            if (inventory.Cursor is null) return;
            rightDragDistributing = true;
            rightDragCraftingSlots.Clear();
            var source = e.OriginalSource as DependencyObject;
            var slot = FindAncestor<Button>(source);
            if (slot?.Tag is int slotIndex && slotIndex >= 0 && slotIndex < InventoryState.CraftingSlotCount)
                rightDragCraftingSlots.Add(slotIndex);
        };
        PreviewMouseRightButtonUp += (_, _) =>
        {
            if (!rightDragDistributing) return;
            rightDragDistributing = false;
            if (rightDragCraftingSlots.Count > 0)
                inventory.DistributeCursorAcrossCraftingSlots(rightDragCraftingSlots, onePerSlot: true);
            rightDragCraftingSlots.Clear();
            RefreshAll();
        };
        Deactivated += (_, _) => { if (inventory.Cursor is not null) { inventory.ReturnCursorToInventory(); RefreshAll(); } };

        Content = root;
        NewChallenge();
    }

    private void NewChallenge()
    {
        completed = false;
        currentMatch = null;
        inventory = new InventoryState();
        var target = Targets[Random.Shared.Next(Targets.Length)];
        challenge = generator.Create(target.Id, distractorSlots: 8);
        for (var i = 0; i < InventoryState.PlayerSlotCount; i++)
            inventory.SetSlot(i, challenge.InitialInventory[i]);
        targetTitle.Text = target.Name;
        status.Text = $"Собери предмет по рецептам Minecraft. Промежуточных этапов: {challenge.MaximumCraftSteps}.";
        RefreshAll();
    }

    private void OnPlayerSlotClick(int index)
    {
        if (completed) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            inventory.ShiftClickPlayerSlot(index);
        else if (Mouse.RightButton == MouseButtonState.Pressed)
            inventory.RightClickPlayerSlot(index);
        else
            inventory.LeftClickPlayerSlot(index);
        RefreshAll();
    }

    private void OnCraftingSlotClick(int index, RoutedEventArgs e)
    {
        if (completed) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            inventory.ShiftClickCraftingSlot(index);
        else if (Mouse.RightButton == MouseButtonState.Pressed)
            inventory.RightClickCraftingSlot(index);
        else
            inventory.LeftClickCraftingSlot(index);
        RefreshAll();
    }

    private void TakeResult()
    {
        if (completed || currentMatch is null) return;

        // Minecraft behavior: normal click takes the crafted stack onto the cursor.
        // Shift-click crafts repeatedly and inserts each result into the player inventory.
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var crafted = false;
        while (currentMatch is not null)
        {
            var result = new InventoryStack(currentMatch.Recipe.ResultItemId, currentMatch.Recipe.ResultCount);
            var canReceive = shift ? inventory.CanInsert(result) : inventory.CanAddToCursor(result);
            if (!canReceive)
            {
                status.Text = shift ? "Недостаточно места в инвентаре." : "Сначала освободи курсор или положи предмет в инвентарь.";
                break;
            }

            var match = currentMatch;
            engine.CraftOnce(inventory, match);
            if (shift)
                inventory.Insert(result);
            else
                inventory.TryAddToCursor(result);

            crafted = true;
            RefreshAll();
            if (!shift) break;
        }

        if (crafted && (inventory.Slots.Any(s => s?.ItemId == challenge.TargetItemId) ||
                        inventory.Cursor?.ItemId == challenge.TargetItemId))
        {
            completed = true;
            status.Text = "✓ ПРЕДМЕТ СОЗДАН. ПРОВЕРКА ПРОЙДЕНА!";
            status.Foreground = Brush("#FF74E58C");
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
            timer.Tick += (_, _) => { timer.Stop(); DialogResult = true; Close(); };
            timer.Start();
        }
    }

    private void RefreshAll()
    {
        for (var i = 0; i < playerSlots.Length; i++)
            SetSlotContent(playerSlots[i], inventory.GetSlot(i));
        for (var i = 0; i < craftingSlots.Length; i++)
            SetSlotContent(craftingSlots[i], inventory.GetCraftingSlot(i));
        currentMatch = engine.FindMatch(inventory.CraftingSlots);
        resultSlot.Content = null;
        if (currentMatch is not null)
            SetSlotContent(resultSlot, new InventoryStack(currentMatch.Recipe.ResultItemId, currentMatch.Recipe.ResultCount));
        else
            SetSlotContent(resultSlot, null);
        UpdateCursorVisual(Mouse.GetPosition((IInputElement)Content));
    }

    private void UpdateCursorVisual(Point position)
    {
        var held = inventory.Cursor;
        if (held is null)
        {
            cursorItemVisual.Visibility = Visibility.Collapsed;
            cursorItemVisual.Children.Clear();
            return;
        }

        cursorItemVisual.Children.Clear();
        cursorItemVisual.Children.Add(CreateItemVisual(held.ItemId, 40));
        if (held.Count > 1)
        {
            cursorItemVisual.Children.Add(new TextBlock
            {
                Text = held.Count.ToString(),
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 1, Opacity = 1 }
            });
        }

        Canvas.SetLeft(cursorItemVisual, Math.Max(0, position.X + 10));
        Canvas.SetTop(cursorItemVisual, Math.Max(0, position.Y + 10));
        cursorItemVisual.Visibility = Visibility.Visible;
    }


    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private static void SetSlotContent(ContentControl slot, InventoryStack? stack)
    {
        var grid = new Grid();
        if (stack is not null)
        {
            grid.Children.Add(CreateItemVisual(stack.ItemId, 38));
            if (stack.Count > 1)
            {
                var count = new TextBlock
                {
                    Text = stack.Count.ToString(),
                    Foreground = Brushes.White,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 1, Opacity = 1 }
                };
                grid.Children.Add(count);
            }
        }
        slot.Content = grid;
    }

    // Minecraft-style GUI item renderer. Block items are rendered as textured
    // cuboids in a perspective viewport; flat/generated item icons remain pixel-perfect.
    private static readonly HashSet<string> BlockItemIds = new(StringComparer.Ordinal)
    {
        "dirt", "stone", "cobblestone", "oak_planks", "acacia_planks",
        "oak_log", "acacia_log"
    };

    private static FrameworkElement CreateItemVisual(string itemId, double size)
    {
        var texture = LoadItemTexture(itemId);
        var name = itemId.Split(':').Last();
        if (!BlockItemIds.Contains(name))
        {
            var sprite = new Image
            {
                Source = texture,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.NearestNeighbor);
            return sprite;
        }

        var viewport = new Viewport3D
        {
            Width = size,
            Height = size,
            ClipToBounds = true,
            IsHitTestVisible = false
        };
        var camera = new PerspectiveCamera
        {
            Position = new Point3D(2.6, 2.5, 3.2),
            LookDirection = new Vector3D(-2.6, -2.5, -3.2),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 35
        };
        viewport.Camera = camera;

        var modelGroup = new Model3DGroup();
        modelGroup.Children.Add(new AmbientLight(Color.FromRgb(115, 115, 115)));
        modelGroup.Children.Add(new DirectionalLight(Color.FromRgb(255, 255, 255), new Vector3D(-1, -2, -3)));
        modelGroup.Children.Add(new DirectionalLight(Color.FromRgb(125, 125, 125), new Vector3D(2, 1, 2)));

        // Minecraft GUI block silhouette: three visible faces with perspective.
        // Each face uses the supplied vanilla block texture, nearest-neighbour sampled.
        AddTexturedFace(modelGroup, texture,
            new Point3D(-0.5, 0.5, -0.5), new Point3D(0.5, 0.5, -0.5),
            new Point3D(0.5, 0.5, 0.5), new Point3D(-0.5, 0.5, 0.5));
        AddTexturedFace(modelGroup, texture,
            new Point3D(-0.5, -0.5, 0.5), new Point3D(0.5, -0.5, 0.5),
            new Point3D(0.5, 0.5, 0.5), new Point3D(-0.5, 0.5, 0.5));
        AddTexturedFace(modelGroup, texture,
            new Point3D(0.5, -0.5, -0.5), new Point3D(0.5, -0.5, 0.5),
            new Point3D(0.5, 0.5, 0.5), new Point3D(0.5, 0.5, -0.5));

        var visual = new ModelVisual3D { Content = modelGroup };
        viewport.Children.Add(visual);
        return viewport;
    }

    private static void AddTexturedFace(Model3DGroup group, BitmapSource texture,
        Point3D a, Point3D b, Point3D c, Point3D d)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection { a, b, c, d },
            TextureCoordinates = new PointCollection
            {
                new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0)
            },
            TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
        };
        var brush = new ImageBrush(texture)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
            Viewport = new Rect(0, 0, 1, 1),
            ViewportUnits = BrushMappingMode.RelativeToBoundingBox
        };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        var material = new DiffuseMaterial(brush);
        group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
    }

    private static BitmapImage LoadItemTexture(string itemId)
    {
        var name = itemId.Split(':').Last();
        var uri = new Uri($"pack://application:,,,/BloodrusherLauncher;component/Assets/Minecraft/Items/{name}.png", UriKind.Absolute);
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private Border MakePanel() => new()
    {
        Background = new LinearGradientBrush(PanelTop, PanelBottom, 90),
        BorderBrush = new SolidColorBrush(Color.FromRgb(82, 65, 47)),
        BorderThickness = new Thickness(3),
        Padding = new Thickness(12),
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 3, Opacity = 0.35 }
    };

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text,
        Foreground = Brush("#FF3A3025"),
        FontSize = 11,
        FontWeight = FontWeights.Black,
        Margin = new Thickness(2, 0, 0, 8)
    };

    private static Button CreateSlot(double size = 48)
    {
        var button = new Button
        {
            Width = size,
            Height = size,
            Margin = new Thickness(2),
            Padding = new Thickness(2),
            Background = new SolidColorBrush(SlotDark),
            BorderBrush = new SolidColorBrush(SlotLight),
            BorderThickness = new Thickness(3),
            Foreground = Brushes.White,
            Focusable = false,
            Cursor = Cursors.Hand
        };
        button.Content = new Grid();
        return button;
    }

    private Button PixelButton(string label, Action action, double width)
    {
        var button = new Button
        {
            Content = label,
            Width = width,
            Height = 36,
            Margin = new Thickness(5, 0, 0, 0),
            Background = Brush("#FF55432F"),
            BorderBrush = Brush("#FFB99A69"),
            BorderThickness = new Thickness(2),
            Foreground = Brushes.White,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
}
