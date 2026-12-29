using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BloodrusherLauncher;

/// <summary>
/// Client-side Redstone routing puzzle. The server must issue and validate
/// production challenges; this window is only the launcher UI/prototype.
/// </summary>
internal sealed class RedstoneCaptchaWindow : Window
{
    private const int Size = 4;
    private const int MinPath = 8;
    private const int MaxPath = 12;
    private static readonly Random Random = new();
    private readonly Tile[,] tiles = new Tile[Size, Size];
    private readonly Button[,] buttons = new Button[Size, Size];
    private readonly Grid board = new();
    private readonly Grid outerBoard = new();
    private readonly TextBlock sourceMarker = new()
    {
        Text = "🔥",
        FontSize = 25,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock targetMarker = new()
    {
        Text = "TNT",
        FontSize = 14,
        FontWeight = FontWeights.Bold,
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock status = new();
    private static readonly int[,] Directions = { { 0, -1 }, { 1, 0 }, { 0, 1 }, { -1, 0 } };
    private Puzzle puzzle = null!;
    private bool completed;

    public RedstoneCaptchaWindow(string theme)
    {
        var accent = theme.Contains("миф", StringComparison.OrdinalIgnoreCase) || theme.Contains("myth", StringComparison.OrdinalIgnoreCase)
            ? Color.FromRgb(154, 114, 232)
            : theme.Contains("тём", StringComparison.OrdinalIgnoreCase) || theme.Contains("тем", StringComparison.OrdinalIgnoreCase) || theme.Contains("dark", StringComparison.OrdinalIgnoreCase)
                ? Color.FromRgb(119, 125, 139)
                : Color.FromRgb(224, 68, 80);
        var accentBrush = new SolidColorBrush(accent);
        Background = new SolidColorBrush(Color.FromRgb(11, 11, 17));
        Foreground = Brushes.White;
        Title = "Bloodrusher — Проверка";
        Width = 650;
        Height = 690;
        MinWidth = 650;
        MinHeight = 690;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;

        var root = new Grid { Margin = new Thickness(24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new TextBlock
        {
            Text = "ПОДОЖГИ TNT",
            FontSize = 25,
            FontWeight = FontWeights.Bold,
            Foreground = accentBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 5)
        };
        root.Children.Add(heading);
        var subtitle = new TextBlock
        {
            Text = "Поверни редстоун-блоки и проведи сигнал от факела к TNT.",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(169, 165, 170)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 16)
        };
        Grid.SetRow(subtitle, 1);
        root.Children.Add(subtitle);

        var boardFrame = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(20, 20, 29)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(52, 49, 59)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        for (var i = 0; i < 6; i++)
        {
            outerBoard.RowDefinitions.Add(new RowDefinition { Height = i is 0 or 5 ? new GridLength(42) : new GridLength(72) });
            outerBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = i is 0 or 5 ? new GridLength(42) : new GridLength(72) });
        }
        board.Width = 288;
        board.Height = 288;
        for (var i = 0; i < Size; i++)
        {
            board.RowDefinitions.Add(new RowDefinition { Height = new GridLength(72) });
            board.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        }
        for (var row = 0; row < Size; row++)
        for (var col = 0; col < Size; col++)
        {
            var button = new Button
            {
                Width = 68,
                Height = 68,
                Padding = new Thickness(0),
                Margin = new Thickness(2),
                Background = new SolidColorBrush(Color.FromRgb(37, 37, 48)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(70, 67, 78)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = (row, col)
            };
            button.Click += OnTileClick;
            buttons[row, col] = button;
            Grid.SetRow(button, row);
            Grid.SetColumn(button, col);
            board.Children.Add(button);
        }
        Grid.SetRow(board, 1);
        Grid.SetColumn(board, 1);
        Grid.SetRowSpan(board, Size);
        Grid.SetColumnSpan(board, Size);
        outerBoard.Children.Add(board);

        outerBoard.Children.Add(sourceMarker);
        outerBoard.Children.Add(targetMarker);
        boardFrame.Child = outerBoard;
        Grid.SetRow(boardFrame, 2);
        root.Children.Add(boardFrame);

        status.Text = "Маршрут содержит не менее 8 блоков. Нажимай на блоки, чтобы вращать их.";
        status.Foreground = new SolidColorBrush(Color.FromRgb(169, 165, 170));
        status.FontSize = 11;
        status.TextAlignment = TextAlignment.Center;
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 14, 0, 10);
        Grid.SetRow(status, 3);
        root.Children.Add(status);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var reset = MakeButton("НОВАЯ СХЕМА", accentBrush, () => NewPuzzle());
        var cancel = MakeButton("ОТМЕНА", new SolidColorBrush(Color.FromRgb(42, 42, 52)), () => { DialogResult = false; Close(); });
        actions.Children.Add(reset);
        actions.Children.Add(cancel);
        Grid.SetRow(actions, 4);
        root.Children.Add(actions);
        Content = root;
        NewPuzzle();
    }

    private void UpdateMarkerPositions()
    {
        PlaceMarker(sourceMarker, puzzle.Start, puzzle.StartSide);
        PlaceMarker(targetMarker, puzzle.Finish, puzzle.FinishSide);
    }

    private static void PlaceMarker(UIElement marker, int cell, int side)
    {
        var row = cell / Size + 1;
        var col = cell % Size + 1;
        switch (side)
        {
            case 0: row = 0; break;
            case 1: col = Size + 1; break;
            case 2: row = Size + 1; break;
            case 3: col = 0; break;
        }

        Grid.SetRow(marker, row);
        Grid.SetColumn(marker, col);
    }

    private Button MakeButton(string text, Brush background, Action action)
    {
        var button = new Button
        {
            Content = text,
            Height = 38,
            MinWidth = 145,
            Margin = new Thickness(5, 0, 5, 0),
            Padding = new Thickness(12, 0, 12, 0),
            Background = background,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private void NewPuzzle()
    {
        completed = false;
        puzzle = GeneratePuzzle();
        UpdateMarkerPositions();
        for (var row = 0; row < Size; row++)
        for (var col = 0; col < Size; col++)
        {
            var index = row * Size + col;
            tiles[row, col] = new Tile(puzzle.Ports[index].ToArray());
            DrawTile(row, col, false);
        }
        status.Text = $"Найди соединение от 🔥 до 🧨. Минимальная длина маршрута — {MinPath} блоков.";
    }

    private static Puzzle GeneratePuzzle()
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var boundary = Enumerable.Range(0, 16)
                .SelectMany(index => BoundarySides(index).Select(side => (Index: index, Side: side)))
                .OrderBy(_ => Random.Next())
                .ToArray();
            foreach (var start in boundary)
            {
                var targetLength = Random.Next(MinPath, MaxPath + 1);
                var path = new List<int> { start.Index };
                var used = new HashSet<int> { start.Index };
                if (!FindPath(start.Index, -1, targetLength, path, used, out var finish, out var finishSide))
                    continue;

                var ports = new int[16][];
                for (var i = 0; i < 16; i++)
                    ports[i] = Random.Next(2) == 0 ? new[] { 0, 2 } : new[] { 1, 3 };

                for (var i = 0; i < path.Count; i++)
                {
                    var current = path[i];
                    var required = new List<int>();
                    if (i == 0) required.Add(start.Side);
                    else required.Add(DirectionBetween(path[i], path[i - 1]));
                    if (i == path.Count - 1) required.Add(finishSide);
                    else required.Add(DirectionBetween(path[i], path[i + 1]));
                    ports[current] = required.Distinct().ToArray();
                }

                // Scramble every tile by a random quarter-turn. The solution is
                // deliberately not exposed to the UI or used by the validator.
                foreach (var tile in ports)
                {
                    var turns = Random.Next(4);
                    for (var turn = 0; turn < turns; turn++)
                        for (var p = 0; p < tile.Length; p++)
                            tile[p] = (tile[p] + 1) % 4;
                }
                return new Puzzle(ports, start.Index, finish, start.Side, finishSide, path.Count);
            }
        }
        throw new InvalidOperationException("Не удалось сгенерировать маршрут CAPTCHA.");
    }

    private static bool FindPath(int current, int previous, int targetLength, List<int> path, HashSet<int> used, out int finish, out int finishSide)
    {
        finish = -1;
        finishSide = -1;
        if (path.Count == targetLength)
        {
            var incoming = previous < 0 ? -1 : DirectionBetween(current, previous);
            var exits = BoundarySides(current).Where(side => side != incoming).ToArray();
            if (exits.Length > 0)
            {
                finish = current;
                finishSide = exits[Random.Next(exits.Length)];
                return true;
            }
            return false;
        }

        var candidates = Enumerable.Range(0, 4)
            .Select(side => (Row: current / Size + Directions[side, 1], Col: current % Size + Directions[side, 0]))
            .Where(p => p.Row >= 0 && p.Row < Size && p.Col >= 0 && p.Col < Size)
            .Select(p => p.Row * Size + p.Col)
            .Where(next => next != previous && !used.Contains(next))
            .OrderBy(_ => Random.Next())
            .ToArray();

        foreach (var next in candidates)
        {
            used.Add(next);
            path.Add(next);
            if (FindPath(next, current, targetLength, path, used, out finish, out finishSide))
                return true;
            path.RemoveAt(path.Count - 1);
            used.Remove(next);
        }
        return false;
    }

    private static int[] BoundarySides(int index)
    {
        var row = index / Size;
        var col = index % Size;
        var result = new List<int>();
        if (row == 0) result.Add(0);
        if (col == Size - 1) result.Add(1);
        if (row == Size - 1) result.Add(2);
        if (col == 0) result.Add(3);
        return result.ToArray();
    }

    private static int DirectionBetween(int from, int to)
    {
        var dr = to / Size - from / Size;
        var dc = to % Size - from % Size;
        if (dr == -1) return 0;
        if (dc == 1) return 1;
        if (dr == 1) return 2;
        return 3;
    }

    private void OnTileClick(object sender, RoutedEventArgs e)
    {
        if (completed || sender is not Button { Tag: ValueTuple<int, int> position }) return;
        var tile = tiles[position.Item1, position.Item2];
        tile.Ports = tile.Ports.Select(port => (port + 1) % 4).ToArray();
        DrawTile(position.Item1, position.Item2, false);
        var active = TraceSignal();
        for (var row = 0; row < Size; row++)
        for (var col = 0; col < Size; col++)
            DrawTile(row, col, active.Contains(row * Size + col));

        if (active.Contains(puzzle.Finish) && tiles[puzzle.Finish / Size, puzzle.Finish % Size].Ports.Contains(puzzle.FinishSide))
        {
            completed = true;
            status.Text = "СИГНАЛ ДОШЁЛ ДО TNT! Проверка пройдена.";
            status.Foreground = new SolidColorBrush(Color.FromRgb(255, 104, 112));

            // Keep the completed redstone path visible briefly so the active
            // sprite state is actually seen before the CAPTCHA window closes.
            var successTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(650)
            };
            successTimer.Tick += (_, _) =>
            {
                successTimer.Stop();
                DialogResult = true;
                Close();
            };
            successTimer.Start();
        }
        else
        {
            status.Text = $"Сигнал активировал {active.Count} блок(ов). Продолжай вращать.";
        }
    }

    private HashSet<int> TraceSignal()
    {
        var active = new HashSet<int>();
        var queue = new Queue<int>();
        if (!tiles[puzzle.Start / Size, puzzle.Start % Size].Ports.Contains(puzzle.StartSide))
            return active;
        active.Add(puzzle.Start);
        queue.Enqueue(puzzle.Start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var row = current / Size;
            var col = current % Size;
            foreach (var port in tiles[row, col].Ports)
            {
                var nr = row + Directions[port, 1];
                var nc = col + Directions[port, 0];
                if (nr < 0 || nr >= Size || nc < 0 || nc >= Size)
                {
                    if (current == puzzle.Finish && port == puzzle.FinishSide)
                        return active;
                    continue;
                }
                var neighbor = tiles[nr, nc];
                var opposite = (port + 2) % 4;
                if (!neighbor.Ports.Contains(opposite)) continue;
                var next = nr * Size + nc;
                if (active.Add(next)) queue.Enqueue(next);
            }
        }
        return active;
    }

    private static readonly Dictionary<string, System.Windows.Media.Imaging.BitmapImage> TileTextureCache = new(StringComparer.Ordinal);

    private static System.Windows.Media.Imaging.BitmapImage GetTileTexture(string assetName)
    {
        if (TileTextureCache.TryGetValue(assetName, out var cached))
            return cached;

        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(
            $"pack://application:,,,/BloodrusherLauncher;component/Assets/RedstoneCaptcha/{assetName}.png",
            UriKind.Absolute);
        image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        TileTextureCache.Add(assetName, image);
        return image;
    }

    private void DrawTile(int row, int col, bool active)
    {
        var ports = tiles[row, col].Ports.OrderBy(port => port).ToArray();
        var rotation = 0d;
        string shape;

        if (ports.Length == 2 && ((ports[0] == 0 && ports[1] == 2) || (ports[0] == 1 && ports[1] == 3)))
        {
            shape = "straight";
            rotation = ports[0] == 0 ? 90 : 0;
        }
        else if (ports.Length == 2)
        {
            (shape, rotation) = (ports[0], ports[1]) switch
            {
                (0, 1) => ("corner_up_right", 0d),
                (1, 2) => ("corner_down_right", 0d),
                (2, 3) => ("corner_up_right", 180d),
                (0, 3) => ("corner_down_right", 180d),
                _ => ("straight", 0d)
            };
        }
        else
        {
            shape = "straight";
        }

        var state = active ? "on" : "off";
        var image = new Image
        {
            Width = 64,
            Height = 64,
            Stretch = Stretch.Fill,
            Source = GetTileTexture($"redstone_{shape}_{state}"),
            RenderTransform = new RotateTransform(rotation, 32, 32),
            SnapsToDevicePixels = true
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        buttons[row, col].Content = image;
        buttons[row, col].Background = Brushes.Transparent;
        buttons[row, col].BorderBrush = new SolidColorBrush(active
            ? Color.FromRgb(230, 60, 72)
            : Color.FromRgb(70, 67, 78));
    }

    private sealed class Tile(int[] ports)
    {
        public int[] Ports { get; set; } = ports;
    }

    private sealed record Puzzle(int[][] Ports, int Start, int Finish, int StartSide, int FinishSide, int Length);
}
