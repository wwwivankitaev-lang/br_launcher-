using System.IO;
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
    private static readonly (string Id, string Name)[] Targets = BuildTargets();

    private static (string Id, string Name)[] BuildTargets()
    {
        var targets = new List<(string Id, string Name)>
        {
            ("minecraft:chest", "Сундук"),
            ("minecraft:crafting_table", "Верстак"),
            ("minecraft:furnace", "Печь"),
            ("minecraft:stick", "Палки (4 шт.)"),
            ("minecraft:torch", "Факелы (4 шт.)"),
            ("minecraft:bucket", "Ведро"),
            ("minecraft:white_bed", "Белая кровать"),
            ("minecraft:bread", "Хлеб"),
            ("minecraft:oak_boat", "Дубовая лодка")
        };

        var woods = new Dictionary<string, string>
        {
            ["oak"] = "Дубовые доски", ["spruce"] = "Еловые доски", ["birch"] = "Берёзовые доски",
            ["jungle"] = "Тропические доски", ["acacia"] = "Акациевые доски", ["dark_oak"] = "Доски из тёмного дуба",
            ["mangrove"] = "Мангровые доски", ["cherry"] = "Вишнёвые доски", ["bamboo"] = "Бамбуковые доски",
            ["crimson"] = "Багровые доски", ["warped"] = "Искажённые доски", ["pale_oak"] = "Доски из бледного дуба"
        };
        foreach (var (id, name) in woods)
            targets.Add(($"minecraft:{id}_planks", name));

        var tiers = new Dictionary<string, (string Masculine, string Feminine)>
        {
            ["wooden"] = ("Деревянный", "Деревянная"), ["stone"] = ("Каменный", "Каменная"),
            ["iron"] = ("Железный", "Железная"), ["golden"] = ("Золотой", "Золотая"),
            ["diamond"] = ("Алмазный", "Алмазная")
        };
        var tools = new Dictionary<string, string>
        {
            ["pickaxe"] = "кирка", ["axe"] = "топор", ["shovel"] = "лопата",
            ["hoe"] = "мотыга", ["sword"] = "меч"
        };
        foreach (var (tierId, adjectives) in tiers)
        foreach (var (toolId, toolName) in tools)
        {
            var adjective = toolId is "pickaxe" or "shovel" or "hoe" ? adjectives.Feminine : adjectives.Masculine;
            targets.Add(($"minecraft:{tierId}_{toolId}", $"{adjective} {toolName}"));
        }

        var armorTiers = new Dictionary<string, (string Singular, string Plural)>
        {
            ["leather"] = ("Кожаный", "Кожаные"), ["iron"] = ("Железный", "Железные"),
            ["golden"] = ("Золотой", "Золотые"), ["diamond"] = ("Алмазный", "Алмазные")
        };
        var armorParts = new Dictionary<string, string>
        {
            ["helmet"] = "шлем", ["chestplate"] = "нагрудник",
            ["leggings"] = "поножи", ["boots"] = "ботинки"
        };
        foreach (var (tierId, adjectives) in armorTiers)
        foreach (var (partId, partName) in armorParts)
        {
            var adjective = partId is "leggings" or "boots" ? adjectives.Plural : adjectives.Singular;
            targets.Add(($"minecraft:{tierId}_{partId}", $"{adjective} {partName}"));
        }

        return targets.ToArray();
    }

    private static string GetItemDisplayName(string itemId)
    {
        var exact = Targets.FirstOrDefault(target => target.Id == itemId);
        if (!string.IsNullOrWhiteSpace(exact.Name))
            return exact.Name;

        var name = itemId.Split(':').Last();
        return name switch
        {
            "oak_log" => "Дубовое бревно",
            "spruce_log" => "Еловое бревно",
            "birch_log" => "Берёзовое бревно",
            "jungle_log" => "Бревно тропического дерева",
            "acacia_log" => "Акациевое бревно",
            "dark_oak_log" => "Бревно тёмного дуба",
            "mangrove_log" => "Мангровое бревно",
            "cherry_log" => "Вишнёвое бревно",
            "bamboo_block" => "Блок бамбука",
            "crimson_stem" => "Багровый стебель",
            "warped_stem" => "Искажённый стебель",
            "pale_oak_log" => "Бревно бледного дуба",
            "oak_planks" => "Дубовые доски",
            "acacia_planks" => "Акациевые доски",
            "stick" => "Палка",
            "coal" => "Уголь",
            "iron_ingot" => "Железный слиток",
            "gold_ingot" => "Золотой слиток",
            "diamond" => "Алмаз",
            "wheat" => "Пшеница",
            "white_wool" => "Белая шерсть",
            "leather" => "Кожа",
            "cobblestone" => "Булыжник",
            "dirt" => "Земля",
            "stone" => "Камень",
            "apple" => "Яблоко",
            _ => name.Replace('_', ' ')
        };
    }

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
    private bool rightDragHadCursor;
    private (bool IsCrafting, int Index)? rightDragStart;
    private readonly HashSet<int> rightDragCraftingSlots = new();

    public CraftingCaptchaWindow(string theme)
    {
        this.theme = theme ?? string.Empty;
        Title = "Bloodrusher — Minecraft Crafting CAPTCHA";
        // Preserve the designed layout ratio while scaling it into the launcher.
        Width = 702;
        Height = 592;
        MinWidth = 560;
        MinHeight = 474;
        MaxWidth = 702;
        MaxHeight = 592;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.FromRgb(24, 21, 18));
        FontFamily = new FontFamily("Segoe UI");

        var root = new Grid { Width = 900, Height = 760, Margin = new Thickness(22) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = "BLOODRUSHER  /  ЗАДАНИЕ НА КРАФТ",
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
            slot.Tag = $"craft:{i}";
            var index = i;
            slot.Click += (_, e) => OnCraftingSlotClick(index, e);
            slot.MouseEnter += (_, _) =>
            {
                // Place one item immediately when the held right button enters a new
                // crafting slot. Do not wait for MouseUp.
                if (!rightDragDistributing || !rightDragHadCursor ||
                    Mouse.RightButton != MouseButtonState.Pressed ||
                    inventory.Cursor is null || !rightDragCraftingSlots.Add(index))
                    return;

                inventory.RightClickCraftingSlot(index);
                RefreshAll();
            };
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
            slot.Tag = $"player:{i}";
            slot.Click += (_, _) => OnPlayerSlotClick(index);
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
            slot.Tag = $"player:{i}";
            slot.Click += (_, _) => OnPlayerSlotClick(index);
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
            rightDragDistributing = true;
            rightDragHadCursor = inventory.Cursor is not null;
            rightDragStart = null;
            rightDragCraftingSlots.Clear();

            var slot = FindAncestor<Button>(e.OriginalSource as DependencyObject);
            if (slot?.Tag is string tag)
            {
                var parts = tag.Split(':');
                if (parts.Length == 2 && int.TryParse(parts[1], out var index))
                {
                    var isCrafting = parts[0] == "craft";
                    rightDragStart = (isCrafting, index);
                    if (isCrafting && rightDragHadCursor)
                    {
                        rightDragCraftingSlots.Add(index);
                        // The first slot is filled on button-down, just like the
                        // subsequent slots are filled on MouseEnter.
                        inventory.RightClickCraftingSlot(index);
                        RefreshAll();
                    }
                }
            }
        };
        PreviewMouseRightButtonUp += (_, e) =>
        {
            if (!rightDragDistributing) return;
            e.Handled = true;
            rightDragDistributing = false;

            // Right-drag placement has already happened incrementally on
            // button-down and every MouseEnter. A click without a held stack is
            // handled once here, on release.
            if (!rightDragHadCursor && rightDragStart is { } start)
            {
                if (start.IsCrafting) inventory.RightClickCraftingSlot(start.Index);
                else inventory.RightClickPlayerSlot(start.Index);
            }

            rightDragHadCursor = false;
            rightDragStart = null;
            rightDragCraftingSlots.Clear();
            RefreshAll();
        };
        Deactivated += (_, _) => { if (inventory.Cursor is not null) { inventory.ReturnCursorToInventory(); RefreshAll(); } };

        Content = new Viewbox
        {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Child = root
        };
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
        slot.ToolTip = stack is null ? null : $"{GetItemDisplayName(stack.ItemId)} × {stack.Count}";
    }

    private static FrameworkElement CreateItemVisual(string itemId, double size)
    {
        try
        {
            var name = itemId.Split(':').Last();
            if (name is "crimson_stem" or "warped_stem")
                return CreateIsometricStemVisual(name, size);
            if (name == "white_bed")
                return CreateWhiteBedVisual(size);

            var sprite = new Image
            {
                Source = LoadItemTexture(itemId),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true,
                ToolTip = GetItemDisplayName(itemId)
            };
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.NearestNeighbor);
            return sprite;
        }
        catch (IOException)
        {
            // A missing optional icon must never crash the CAPTCHA window.
            var fallback = new Border
            {
                Width = size,
                Height = size,
                Background = Brush("#FF6A5945"),
                BorderBrush = Brush("#FFB99A69"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = GetItemDisplayName(itemId),
                    Foreground = Brushes.White,
                    FontSize = Math.Max(7, size / 7),
                    FontWeight = FontWeights.Bold,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                ToolTip = itemId
            };
            return fallback;
        }
    }

    private static FrameworkElement CreateIsometricStemVisual(string name, double size)
    {
        var side = LoadBitmap($"Assets/Minecraft/Items/{name}.png");
        var top = LoadBitmap($"Assets/Minecraft/Items/{name}_top.png");
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawTexturedPolygon(dc, side, new Rect(3, 8, 13, 16),
                new Point(3, 8), new Point(16, 15), new Point(16, 29), new Point(3, 22));
            DrawTexturedPolygon(dc, side, new Rect(16, 8, 13, 16),
                new Point(16, 15), new Point(29, 8), new Point(29, 22), new Point(16, 29));
            DrawTexturedPolygon(dc, top, new Rect(3, 2, 26, 14),
                new Point(3, 8), new Point(16, 2), new Point(29, 8), new Point(16, 15));
        }

        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        var image = new Image { Source = bitmap, Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        return image;
    }

    private static FrameworkElement CreateWhiteBedVisual(double size)
    {
        var wool = LoadBitmap("Assets/Minecraft/Items/white_wool.png");
        var wood = LoadBitmap("Assets/Minecraft/Items/oak_planks.png");
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Small isometric inventory icon: wooden frame and legs, white mattress,
            // pillow and raised headboard. The bed entity UV atlas is deliberately
            // not used as if it were a flat inventory icon.
            DrawTexturedPolygon(dc, wood, new Rect(8, 13, 18, 12),
                new Point(8, 13), new Point(21, 7), new Point(27, 10), new Point(14, 17));
            DrawTexturedPolygon(dc, wood, new Rect(14, 17, 13, 8),
                new Point(14, 17), new Point(27, 10), new Point(27, 14), new Point(14, 22));
            DrawTexturedPolygon(dc, wool, new Rect(7, 7, 21, 12),
                new Point(7, 12), new Point(20, 6), new Point(29, 10), new Point(16, 17));
            DrawTexturedPolygon(dc, wool, new Rect(16, 10, 13, 9),
                new Point(16, 17), new Point(29, 10), new Point(29, 13), new Point(16, 20));
            DrawTexturedPolygon(dc, wool, new Rect(7, 7, 9, 7),
                new Point(7, 12), new Point(12, 9), new Point(16, 11), new Point(11, 14));
            DrawTexturedPolygon(dc, wood, new Rect(7, 12, 4, 9),
                new Point(7, 12), new Point(11, 14), new Point(11, 23), new Point(7, 20));
            DrawTexturedPolygon(dc, wood, new Rect(25, 13, 4, 9),
                new Point(25, 13), new Point(29, 11), new Point(29, 20), new Point(25, 22));
        }

        var bitmap = new RenderTargetBitmap(36, 30, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        var image = new Image { Source = bitmap, Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        return image;
    }

    private static void DrawTexturedPolygon(DrawingContext dc, BitmapSource texture, Rect textureBounds, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points.Skip(1).ToArray(), true, false);
        }
        geometry.Freeze();
        dc.PushClip(geometry);
        dc.DrawRectangle(new ImageBrush(texture) { Stretch = Stretch.Fill }, null, textureBounds);
        dc.Pop();
    }

    private static BitmapSource LoadItemTexture(string itemId)
    {
        var name = itemId.Split(':').Last();
        var baseTexture = LoadBitmap($"Assets/Minecraft/Items/{name}.png");
        if (!name.StartsWith("leather_", StringComparison.Ordinal) ||
            name.EndsWith("_overlay", StringComparison.Ordinal))
            return baseTexture;

        // Vanilla leather armor is a white base layer tinted with the default
        // leather dye, then composited with its detail overlay.
        var overlay = LoadBitmap($"Assets/Minecraft/Items/{name}_overlay.png");
        return ComposeLeatherArmor(baseTexture, overlay);
    }

    private static BitmapImage LoadBitmap(string relativePath)
    {
        var uri = new Uri($"pack://application:,,,/BloodrusherLauncher;component/{relativePath}", UriKind.Absolute);
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static BitmapSource ComposeLeatherArmor(BitmapSource baseSource, BitmapSource overlaySource)
    {
        var baseBitmap = new FormatConvertedBitmap(baseSource, PixelFormats.Bgra32, null, 0);
        var overlayBitmap = new FormatConvertedBitmap(overlaySource, PixelFormats.Bgra32, null, 0);
        var width = baseBitmap.PixelWidth;
        var height = baseBitmap.PixelHeight;
        if (overlayBitmap.PixelWidth != width || overlayBitmap.PixelHeight != height)
            throw new InvalidDataException("Leather armor overlay dimensions do not match its base texture.");

        var stride = width * 4;
        var basePixels = new byte[stride * height];
        var overlayPixels = new byte[stride * height];
        baseBitmap.CopyPixels(basePixels, stride, 0);
        overlayBitmap.CopyPixels(overlayPixels, stride, 0);
        var output = new byte[basePixels.Length];

        const double tintR = 160.0 / 255.0;
        const double tintG = 101.0 / 255.0;
        const double tintB = 64.0 / 255.0;
        for (var i = 0; i < output.Length; i += 4)
        {
            var baseAlpha = basePixels[i + 3] / 255.0;
            var overlayAlpha = overlayPixels[i + 3] / 255.0;
            var outAlpha = overlayAlpha + baseAlpha * (1.0 - overlayAlpha);
            if (outAlpha <= 0)
                continue;

            var tintedB = basePixels[i] * tintB;
            var tintedG = basePixels[i + 1] * tintG;
            var tintedR = basePixels[i + 2] * tintR;
            output[i] = (byte)Math.Clamp((overlayPixels[i] * overlayAlpha + tintedB * baseAlpha * (1.0 - overlayAlpha)) / outAlpha, 0, 255);
            output[i + 1] = (byte)Math.Clamp((overlayPixels[i + 1] * overlayAlpha + tintedG * baseAlpha * (1.0 - overlayAlpha)) / outAlpha, 0, 255);
            output[i + 2] = (byte)Math.Clamp((overlayPixels[i + 2] * overlayAlpha + tintedR * baseAlpha * (1.0 - overlayAlpha)) / outAlpha, 0, 255);
            output[i + 3] = (byte)(outAlpha * 255);
        }

        var result = new WriteableBitmap(width, height, baseBitmap.DpiX, baseBitmap.DpiY, PixelFormats.Bgra32, null);
        result.WritePixels(new Int32Rect(0, 0, width, height), output, stride, 0);
        result.Freeze();
        return result;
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
