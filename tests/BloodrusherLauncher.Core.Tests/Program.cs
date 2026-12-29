using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using BloodrusherLauncher;
using BloodrusherLauncher.Editor;
using Bloodrusher.Application.Abstractions;
using Bloodrusher.Application.Characters;
using Bloodrusher.Application.Settings;
using Bloodrusher.Core.Characters;
using Bloodrusher.Core.Crafting;
using Bloodrusher.Infrastructure.Storage;
using Bloodrusher.Application.Common;
using Bloodrusher.Application.Demo;
using Bloodrusher.Application.Commerce;
using Bloodrusher.Application.Features;
using Bloodrusher.Application.Navigation;
using Bloodrusher.Infrastructure;
using Bloodrusher.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static class Program
{
    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
    }

    private static void Throws<TException>(Action action, string name) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"{name}: expected {typeof(TException).Name}");
    }

    private static void Near(double expected, double actual, string name, double tolerance = 1e-9)
    {
        if (!double.IsFinite(actual) || Math.Abs(expected - actual) > tolerance)
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
    }

    private static WriteableBitmap CreateSkin(int width = 64, int height = 64, bool slim = false)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;
        if (slim && width == 64 && height == 64)
            pixels[20 * stride + 54 * 4 + 3] = 0;

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private sealed partial class TestViewModel : ViewModelBase { }

    private sealed class LifecycleProbe : IPageLifecycle
    {
        public int Entered { get; private set; }
        public int Left { get; private set; }
        public bool ExitTokenWasCancelled { get; private set; }

        public Task OnNavigatedToAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entered++;
            return Task.CompletedTask;
        }

        public Task OnNavigatedFromAsync(CancellationToken cancellationToken)
        {
            Left++;
            ExitTokenWasCancelled = cancellationToken.IsCancellationRequested;
            return Task.CompletedTask;
        }
    }

    private static async Task TestPageLifecycleCoordinator()
    {
        var coordinator = new PageLifecycleCoordinator();
        var home = new LifecycleProbe();
        var profile = new LifecycleProbe();

        Equal(true, await coordinator.NavigateAsync(home), "activate home");
        Equal(1, home.Entered, "home activation count");
        Equal(true, await coordinator.NavigateAsync(profile), "activate profile");
        Equal(1, home.Left, "home deactivation count");
        Equal(true, home.ExitTokenWasCancelled, "home cancellation signalled");
        Equal(1, profile.Entered, "profile activation count");

        Equal(true, await coordinator.NavigateAsync(profile), "same page activation idempotent");
        Equal(1, profile.Entered, "same page not activated twice");

        await coordinator.DisposeAsync();
        Equal(1, profile.Left, "active page deactivated on shutdown");
        Equal(true, profile.ExitTokenWasCancelled, "profile cancellation signalled");
    }

    private sealed class BlockingLifecycleProbe : IPageLifecycle
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task OnNavigatedToAsync(CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public Task OnNavigatedFromAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private static async Task TestPageLifecycleCancelsInFlightActivation()
    {
        var coordinator = new PageLifecycleCoordinator();
        var blockingPage = new BlockingLifecycleProbe();
        var pendingNavigation = coordinator.NavigateAsync(blockingPage);
        await blockingPage.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var nextPage = new LifecycleProbe();
        var nextNavigation = coordinator.NavigateAsync(nextPage);
        try
        {
            await pendingNavigation;
            throw new InvalidOperationException("Superseded page activation should be cancelled.");
        }
        catch (OperationCanceledException)
        {
            // Expected: the newer route cancels the activation before waiting
            // for the transition gate.
        }

        Equal(true, await nextNavigation, "newer navigation completes after cancelling activation");
        await coordinator.DisposeAsync();

        var disposingCoordinator = new PageLifecycleCoordinator();
        var disposingPage = new BlockingLifecycleProbe();
        var pendingDisposeNavigation = disposingCoordinator.NavigateAsync(disposingPage);
        await disposingPage.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var disposal = disposingCoordinator.DisposeAsync();
        try
        {
            await pendingDisposeNavigation;
            throw new InvalidOperationException("Shutdown should cancel page activation.");
        }
        catch (OperationCanceledException)
        {
            // Expected: disposal cancels activation before acquiring the gate.
        }
        await disposal;
    }

    private static byte[] CreatePngHeader(uint width, uint height)
    {
        var header = new byte[24];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(header, 0);
        header[11] = 13;
        header[12] = (byte)'I';
        header[13] = (byte)'H';
        header[14] = (byte)'D';
        header[15] = (byte)'R';
        for (var index = 0; index < 4; index++)
        {
            header[16 + index] = (byte)(width >> (24 - 8 * index));
            header[20 + index] = (byte)(height >> (24 - 8 * index));
        }
        return header;
    }

    private static void TestMinecraftSkinHeaderValidation()
    {
        using var valid = new MemoryStream(CreatePngHeader(64, 64));
        MinecraftSkinPngValidator.ValidateHeader(valid);
        Equal(0L, valid.Position, "skin header validator restores stream position");

        using var invalidSize = new MemoryStream(CreatePngHeader(4096, 4096));
        Throws<InvalidDataException>(
            () => MinecraftSkinPngValidator.ValidateHeader(invalidSize),
            "reject oversized skin dimensions before decode");

        using var invalidSignature = new MemoryStream(new byte[24]);
        Throws<InvalidDataException>(
            () => MinecraftSkinPngValidator.ValidateHeader(invalidSignature),
            "reject non-PNG skin before decode");
    }

    private static void TestEditorImagePathsStayInsideAssetDirectory()
    {
        var store = new EditorConfigurationStore();
        var expected = Path.GetFullPath(Path.Combine(store.AssetDirectory, "Artwork", "cover.png"));
        Equal(expected, store.ResolveImagePath("Artwork/cover.png"), "resolve editor artwork path");
        Equal("", store.ResolveImagePath("../outside.png"), "reject parent traversal in editor artwork path");
        Equal("", store.ResolveImagePath(Path.GetFullPath(Path.Combine(store.AssetDirectory, "outside.png"))),
            "reject absolute editor artwork path");
    }

    private static void TestPageViewCacheOwnership()
    {
        var cache = new PageViewCache<UserControl>();
        var factoryCalls = 0;

        UserControl CreateView()
        {
            factoryCalls++;
            return new UserControl();
        }

        var firstView = cache.GetOrCreate(CreateView);
        var firstHost = new Grid();
        firstHost.Children.Add(firstView);
        firstHost.Children.Remove(firstView);

        // A navigation round trip must return the exact same root after it
        // has been detached, rather than wrapping persistent child controls
        // in a second logical tree.
        var returnedView = cache.GetOrCreate(CreateView);
        Equal(1, factoryCalls, "cached page view factory called once");
        Equal(true, ReferenceEquals(firstView, returnedView), "cached page view identity is stable");

        var nextHost = new Grid();
        nextHost.Children.Add(returnedView);
        Equal(true, ReferenceEquals(nextHost, LogicalTreeHelper.GetParent(returnedView)),
            "cached page view can be reattached after navigation");
        nextHost.Children.Remove(returnedView);
    }

    private static void TestFeatureViewModelState()
    {
        var root = Path.Combine(Path.GetTempPath(), "BloodrusherHomeVm", Guid.NewGuid().ToString("N"));
        var home = new HomePageViewModel(
            new CharacterService(new JsonCharacterRepository(new TestAppPaths(root))));
        home.SetSlideIndex(99, 3);
        Equal(2, home.SlideIndex, "home carousel index clamps");
        home.AdvanceSlide(1, 3);
        Equal(0, home.SlideIndex, "home carousel wraps");

        var shop = new ShopPageViewModel();
        shop.SelectCategory("Коины");
        Equal("Коины", shop.SelectedCategory, "shop category changes");
        shop.SelectCategory("invalid");
        Equal("Коины", shop.SelectedCategory, "shop rejects unknown category");

        var news = new NewsPageViewModel();
        news.SelectCategory("События");
        Equal("События", news.SelectedCategory, "news category changes");
    }

    private static void TestAccountScrollRouting()
    {
        Equal(0.0, ResponsiveMetrics.GetScrollTarget(100, 120, 500), "scroll up clamps at top");
        Equal(220.0, ResponsiveMetrics.GetScrollTarget(100, -120, 500), "scroll down advances content");
        Equal(500.0, ResponsiveMetrics.GetScrollTarget(490, -120, 500), "scroll down clamps at bottom");
        Equal(0.0, ResponsiveMetrics.GetScrollTarget(20, -120, 0), "non-scrollable child yields to parent");
        Equal(0.0, ResponsiveMetrics.GetScrollTarget(double.NaN, 10, 500), "invalid scroll offset is safe");
    }

    private sealed class TestAppPaths(string rootDirectory) : IAppPaths
    {
        public string RootDirectory { get; } = rootDirectory;
        public string CharactersDirectory => Path.Combine(RootDirectory, "Characters");
        public string SettingsDirectory => Path.Combine(RootDirectory, "Settings");
        public string LogsDirectory => Path.Combine(RootDirectory, "Logs");
    }

    private static void AssertDoesNotReference(System.Reflection.Assembly assembly, string forbiddenPrefix)
    {
        var forbidden = assembly.GetReferencedAssemblies()
            .FirstOrDefault(reference => reference.Name?.StartsWith(
                forbiddenPrefix, StringComparison.Ordinal) == true);
        if (forbidden is not null)
            throw new InvalidOperationException(
                $"Architecture boundary violated: {assembly.GetName().Name} references {forbidden.Name}.");
    }

    private static void TestFileLoggerUsesGeneralLogName()
    {
        var root = Path.Combine(Path.GetTempPath(), "BloodrusherLoggerTests", Guid.NewGuid().ToString("N"));
        var paths = new TestAppPaths(root);
        try
        {
            using (var provider = new FileLoggerProvider(paths))
                provider.CreateLogger("test").LogInformation("logger smoke test");

            var generalLog = Path.Combine(paths.LogsDirectory, "launcher.log");
            var crashLog = Path.Combine(paths.LogsDirectory, "launcher-crash.log");
            Equal(true, File.Exists(generalLog), "normal diagnostics use launcher.log");
            Equal(false, File.Exists(crashLog), "normal diagnostics do not create crash log");
            Equal(true, File.ReadAllText(generalLog).Contains("logger smoke test", StringComparison.Ordinal),
                "normal diagnostic entry is persisted");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static void TestArchitectureBoundaries()
    {
        var core = typeof(CharacterProfile).Assembly;
        var application = typeof(ICharacterService).Assembly;
        var infrastructure = typeof(JsonCharacterRepository).Assembly;

        // Domain rules remain independent of UI, storage implementations and
        // application orchestration. Application contracts may depend on Core,
        // but never on Infrastructure or WPF.
        AssertDoesNotReference(core, "Bloodrusher.Application");
        AssertDoesNotReference(core, "Bloodrusher.Infrastructure");
        AssertDoesNotReference(core, "BloodrusherLauncher");
        AssertDoesNotReference(core, "PresentationFramework");
        AssertDoesNotReference(core, "WindowsBase");

        AssertDoesNotReference(application, "Bloodrusher.Infrastructure");
        AssertDoesNotReference(application, "BloodrusherLauncher");
        AssertDoesNotReference(application, "PresentationFramework");
        AssertDoesNotReference(application, "WindowsBase");

        AssertDoesNotReference(infrastructure, "BloodrusherLauncher");
        AssertDoesNotReference(infrastructure, "PresentationFramework");
        AssertDoesNotReference(infrastructure, "WindowsBase");

        var pageViewModels = new[]
        {
            typeof(HomePageViewModel),
            typeof(ProfilePageViewModel),
            typeof(ShopPageViewModel),
            typeof(NewsPageViewModel),
            typeof(AboutPageViewModel),
            typeof(LauncherSettingsViewModel)
        };
        foreach (var pageViewModel in pageViewModels)
        {
            if (!typeof(IPageLifecycle).IsAssignableFrom(pageViewModel))
                throw new InvalidOperationException(
                    $"Page view model {pageViewModel.Name} must implement IPageLifecycle.");
        }
    }

    private static void TestCharacterService()
    {
        var root = Path.Combine(Path.GetTempPath(), "BloodrusherCharacterTests", Guid.NewGuid().ToString("N"));
        var paths = new TestAppPaths(root);
        var repository = new JsonCharacterRepository(paths);
        Directory.CreateDirectory(paths.CharactersDirectory);

        try
        {
            // Load the exact PascalCase JSON shape used by the legacy launcher.
            File.WriteAllText(
                Path.Combine(paths.CharactersDirectory, "characters.json"),
                """
                {
                  "Version": 1,
                  "ActiveCharacterId": "active",
                  "Characters": [
                    { "Id": "older", "Name": "Older", "SkinFile": null, "ModelType": "classic", "CreatedUtc": "2026-01-01T00:00:00Z" },
                    { "Id": "active", "Name": "Active", "SkinFile": null, "ModelType": "classic", "CreatedUtc": "2026-01-02T00:00:00Z" }
                  ]
                }
                """);

            var service = new CharacterService(repository);
            var loaded = service.Load();
            Equal(true, loaded.Succeeded, "legacy character store load");
            Equal(2, service.Characters.Count, "legacy character count");
            Equal("active", service.ActiveCharacterId, "legacy selected character");
            Equal("Active", service.Characters[0].Name, "selected character ordering");

            Equal(CharacterOperationError.InvalidName, service.Create("ab").Error, "short name rejected");
            Equal(CharacterOperationError.DuplicateName, service.Create("ACTIVE").Error, "duplicate name rejected");

            var created = service.Create("New_Player");
            Equal(true, created.Succeeded, "create character");
            Equal(3, service.Characters.Count, "character count after create");
            Equal(created.Character?.Id, service.ActiveCharacterId, "new character becomes active");
            Equal(CharacterOperationError.LimitReached, service.Create("Fourth").Error, "maximum character limit");

            Equal(true, service.Select("older").Succeeded, "select existing character");
            Equal("older", service.ActiveCharacterId, "selected character is persisted");

            var skinName = "older.png";
            var skinPath = repository.ResolveSkinPath(skinName);
            Equal(true, skinPath is not null, "resolve safe skin path");
            File.WriteAllBytes(skinPath!, new byte[] { 137, 80, 78, 71 });
            var skinUpdate = service.UpdateSkin("older", skinName, "slim");
            Equal(true, skinUpdate.Succeeded, "update skin metadata");
            Equal("slim", service.Characters.Single(x => x.Id == "older").ModelType, "skin model type");

            Equal(null, repository.ResolveSkinPath("..\\outside.png"), "reject traversal skin path");
            Equal(null, repository.ResolveSkinPath("folder\\skin.png"), "reject nested skin path");
            
            var deletion = service.Delete("older");
            Equal(true, deletion.Succeeded, "delete character");
            Equal("active", service.ActiveCharacterId, "deleted active character selects next character");
            Equal(false, File.Exists(skinPath!), "deleted character skin cleanup");

            // A second service instance must reload exactly the persisted state.
            var reloaded = new CharacterService(repository);
            Equal(true, reloaded.Load().Succeeded, "reload persisted characters");
            Equal(2, reloaded.Characters.Count, "persisted character count");
            Equal("active", reloaded.ActiveCharacterId, "persisted active character");

            // Corrupt primary data must recover from the last known-good backup.
            File.WriteAllText(Path.Combine(paths.CharactersDirectory, "characters.json"), "{ broken json");
            var recovered = new CharacterService(repository);
            Equal(true, recovered.Load().Succeeded, "recover from backup");
            Equal(3, recovered.Characters.Count, "backup character count");

            // If both files are invalid, mutations are blocked instead of
            // replacing the user's only remaining data with an empty store.
            File.WriteAllText(Path.Combine(paths.CharactersDirectory, "characters.json.bak"), "{ broken backup");
            var protectedService = new CharacterService(repository);
            Equal(false, protectedService.Load().Succeeded, "invalid primary and backup reported");
            Equal(CharacterOperationError.PersistenceFailure,
                protectedService.Create("DoNotOverwrite").Error,
                "mutations blocked after failed load");
            Equal("{ broken json",
                File.ReadAllText(Path.Combine(paths.CharactersDirectory, "characters.json")),
                "failed load never overwrites damaged primary data");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }



    private static void TestCraftingInventoryMechanics()
    {
        var inventory = new InventoryState();
        inventory.SetSlot(0, new InventoryStack("minecraft:oak_planks", 10));
        inventory.RightClickPlayerSlot(0);
        Equal(5, inventory.Cursor!.Count, "right click takes rounded-up half");
        Equal(5, inventory.GetSlot(0)!.Count, "right click leaves other half in slot");
        inventory.LeftClickCraftingSlot(0);
        Equal(5, inventory.GetCraftingSlot(0)!.Count, "left click places cursor stack in crafting grid");
        Equal<InventoryStack?>(null, inventory.Cursor, "cursor empty after full placement");

        inventory.LeftClickCraftingSlot(0);
        inventory.SetSlot(1, new InventoryStack("minecraft:acacia_planks", 20));
        inventory.LeftClickPlayerSlot(1);
        var before = inventory.Cursor!.Count;
        inventory.DistributeCursorAcrossCraftingSlots(new[] { 1, 2, 3 }, onePerSlot: true);
        Equal(before - 3, inventory.Cursor!.Count, "right-drag distribution consumes one per visited slot");
        Equal(1, inventory.GetCraftingSlot(1)!.Count, "right-drag first cell gets one");
        Equal(1, inventory.GetCraftingSlot(2)!.Count, "right-drag second cell gets one");
        Equal(1, inventory.GetCraftingSlot(3)!.Count, "right-drag third cell gets one");

        var full = new InventoryState();
        for (var i = 0; i < InventoryState.PlayerSlotCount; i++)
            full.SetSlot(i, new InventoryStack("minecraft:stone", 64));
        Equal(false, full.CanInsert(new InventoryStack("minecraft:diamond", 1)), "full inventory rejects different item");
        full.SetSlot(35, new InventoryStack("minecraft:diamond", 63));
        Equal(true, full.CanInsert(new InventoryStack("minecraft:diamond", 1)), "matching partial stack has capacity");

        var closing = new InventoryState();
        for (var i = 0; i < InventoryState.PlayerSlotCount; i++)
            closing.SetSlot(i, new InventoryStack("minecraft:stone", 64));
        closing.SetCraftingSlot(0, new InventoryStack("minecraft:stick", 4));
        var returned = closing.CloseCraftingGrid();
        Equal(1, returned.Count, "closing crafting grid returns items that cannot fit");
        Equal<InventoryStack?>(null, closing.GetCraftingSlot(0), "crafting grid emptied on close");

        var collect = new InventoryState();
        collect.SetCursor(new InventoryStack("minecraft:coal", 47));
        collect.SetSlot(0, new InventoryStack("minecraft:coal", 10));
        collect.SetCraftingSlot(0, new InventoryStack("minecraft:coal", 7));
        Equal(17, collect.CollectMatchingItems("minecraft:coal"), "double-click collect moves matching items to cursor");
        Equal(64, collect.Cursor!.Count, "double-click collect fills cursor stack");
        Equal(0, (collect.GetSlot(0)?.Count ?? 0) + (collect.GetCraftingSlot(0)?.Count ?? 0), "double-click collect empties source stacks");
    }

    private static void TestCaptchaCatalogHoeRecipes()
    {
        var engine = new CraftingEngine(CaptchaRecipeCatalog.Create());
        var materials = new[]
        {
            ("wooden", "minecraft:oak_planks"),
            ("stone", "minecraft:cobblestone"),
            ("iron", "minecraft:iron_ingot"),
            ("golden", "minecraft:gold_ingot"),
            ("diamond", "minecraft:diamond")
        };

        foreach (var (tier, materialId) in materials)
        {
            var grid = new InventoryStack?[InventoryState.CraftingSlotCount];
            grid[0] = new InventoryStack(materialId, 1);
            grid[1] = new InventoryStack(materialId, 1);
            grid[4] = new InventoryStack("minecraft:stick", 1);
            grid[7] = new InventoryStack("minecraft:stick", 1);

            var match = engine.FindMatch(grid);
            Equal($"minecraft:{tier}_hoe", match?.Recipe.ResultItemId,
                $"{tier} hoe uses two top materials and two vertically aligned sticks");
            Equal(1, match!.Recipe.ResultCount, $"{tier} hoe output count");

            var oldIncorrectShape = new InventoryStack?[InventoryState.CraftingSlotCount];
            oldIncorrectShape[0] = new InventoryStack(materialId, 1);
            oldIncorrectShape[1] = new InventoryStack(materialId, 1);
            oldIncorrectShape[4] = new InventoryStack("minecraft:stick", 1);
            Equal<RecipeMatch?>(null, engine.FindMatch(oldIncorrectShape),
                $"{tier} hoe rejects the previous incorrect pattern");
        }
    }

    private static void TestCraftingRecipeMatching()
    {
        var shaped = RecipeDefinition.Shaped("test-shape", "minecraft:torch", 4, 1, 2,
            RecipeIngredient.Exact("minecraft:coal"), RecipeIngredient.Exact("minecraft:stick"));
        var shapeless = RecipeDefinition.Shapeless("test-mix", "minecraft:bread", 1,
            RecipeIngredient.Exact("minecraft:wheat"), RecipeIngredient.Exact("minecraft:coal"));
        var engine = new CraftingEngine(new[] { shaped, shapeless });
        var state = new InventoryState();
        state.SetCraftingSlot(3, new InventoryStack("minecraft:coal", 1));
        state.SetCraftingSlot(6, new InventoryStack("minecraft:stick", 1));
        Equal("test-shape", engine.FindMatch(state.CraftingSlots)!.Recipe.Id, "shaped recipe supports offset placement");
        state.SetCraftingSlot(3, new InventoryStack("minecraft:wheat", 1));
        state.SetCraftingSlot(6, new InventoryStack("minecraft:coal", 1));
        Equal("test-mix", engine.FindMatch(state.CraftingSlots)!.Recipe.Id, "shapeless recipe matches unordered ingredients");
        state.SetCraftingSlot(8, new InventoryStack("minecraft:stone", 1));
        Equal<RecipeMatch?>(null, engine.FindMatch(state.CraftingSlots), "extra ingredient invalidates recipe");
    }

    private static void TestLauncherSettings()
    {
        var root = Path.Combine(
            Path.GetTempPath(), "BloodrusherSettingsTests", Guid.NewGuid().ToString("N"));
        var paths = new TestAppPaths(root);
        var repository = new JsonLauncherSettingsRepository(paths);

        try
        {
            var service = new LauncherSettingsService(repository);
            Equal(true, service.Load().Succeeded, "load default launcher settings");
            Equal(LauncherSettings.DefaultTheme, service.Current.Theme, "default theme");
            Equal(LauncherSettings.DefaultRamGigabytes, service.Current.RamGigabytes, "default RAM");

            var firstSave = service.Save(new LauncherSettings
            {
                Theme = "Тёмная",
                Language = "English",
                RamGigabytes = 8,
                NotificationsEnabled = false,
                RunAtWindowsStartup = true
            });
            Equal(true, firstSave.Succeeded, "save first launcher settings version");

            var secondSave = service.Save(service.Current with
            {
                Theme = "Мифическая",
                RamGigabytes = 99,
                CloseBehavior = "invalid"
            });
            Equal(true, secondSave.Succeeded, "save second launcher settings version");
            Equal("Мифическая", service.Current.Theme, "current theme after settings save");
            Equal(16, service.Current.RamGigabytes, "RAM value is clamped");
            Equal("Свернуть в трей", service.Current.CloseBehavior, "invalid close behavior falls back");

            var settingsPath = Path.Combine(paths.SettingsDirectory, "settings.json");
            var backupPath = settingsPath + ".bak";
            Equal(true, File.Exists(settingsPath), "settings file exists");
            Equal(true, File.Exists(backupPath), "settings backup exists");

            File.WriteAllText(settingsPath, "{ malformed settings");
            var recoveredService = new LauncherSettingsService(repository);
            Equal(true, recoveredService.Load().Succeeded, "settings backup recovery");
            Equal("Тёмная", recoveredService.Current.Theme, "backup restores last known good theme");
            Equal("English", recoveredService.Current.Language, "backup restores last known good language");
            Equal(8, recoveredService.Current.RamGigabytes, "backup restores last known good RAM");
            Equal(false, recoveredService.Current.NotificationsEnabled, "backup restores notification preference");
            Equal(false, File.ReadAllText(settingsPath).Contains("malformed", StringComparison.Ordinal),
                "backup recovery repairs the primary settings file");

            var normalized = LauncherSettings.Default with
            {
                Theme = "Unknown",
                Language = "Unknown",
                RamGigabytes = -4
            };
            var normalizedSave = recoveredService.Save(normalized);
            Equal(true, normalizedSave.Succeeded, "save normalized settings");
            var preservedBackup = JsonSerializer.Deserialize<LauncherSettings>(
                File.ReadAllText(backupPath));
            Equal("Тёмная", preservedBackup?.Theme,
                "saving after backup recovery preserves the last good settings backup");
            Equal(LauncherSettings.DefaultTheme, recoveredService.Current.Theme, "invalid theme normalized");
            Equal(LauncherSettings.DefaultLanguage, recoveredService.Current.Language, "invalid language normalized");
            Equal(2, recoveredService.Current.RamGigabytes, "minimum RAM value is clamped");

            foreach (var theme in new[] { "Тёмная", "Кровавая", "Мифическая" })
            {
                var themed = recoveredService.Save(recoveredService.Current with { Theme = theme });
                Equal(true, themed.Succeeded, "save supported theme " + theme);
                Equal(theme, recoveredService.Current.Theme, "supported theme is retained " + theme);
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void TestIndependentCharacterSelectors(ICharacterService service)
    {
        var home = new CharacterSelectorViewModel(service);
        var profile = new CharacterSelectorViewModel(service);

        home.IsDropdownOpen = true;
        home.ShowCreateCharacterPanel = true;
        home.OpenCharacterMenuId = "home-only";
        home.ConfirmingDeleteCharacterId = "home-only";
        home.DeleteCharacterConfirmed = true;
        home.CharacterFormError = "home error";
        home.NewCharacterNameDraft = "HomeDraft";

        Equal(false, profile.IsDropdownOpen, "profile dropdown starts closed");
        Equal(false, profile.ShowCreateCharacterPanel, "profile create form starts closed");
        Equal(null, profile.OpenCharacterMenuId, "profile row menu is isolated");
        Equal(null, profile.ConfirmingDeleteCharacterId, "profile delete confirmation is isolated");
        Equal(false, profile.DeleteCharacterConfirmed, "profile delete checkbox is isolated");
        Equal(null, profile.CharacterFormError, "profile validation state is isolated");
        Equal(string.Empty, profile.NewCharacterNameDraft, "profile draft is isolated");

        home.ResetForNavigation();
        Equal(false, home.IsDropdownOpen, "home dropdown closes on navigation");
        Equal(null, home.OpenCharacterMenuId, "home row menu clears on navigation");
        Equal(null, home.CharacterFormError, "home validation error clears on navigation");
        Equal(false, profile.IsDropdownOpen, "resetting home does not change profile");
    }

    private static void TestDemoLedgerPersistence()
    {
        var root = Path.Combine(Path.GetTempPath(), "BloodrusherDemoLedgerTests", Guid.NewGuid().ToString("N"));
        var repository = new JsonDemoLedgerRepository(new TestAppPaths(root));
        try
        {
            var service = new DemoLedgerService(repository, TimeProvider.System);
            Equal(true, service.TopUp(5).Succeeded, "first demo ledger save");
            Equal(true, service.TopUp(6).Succeeded, "second demo ledger save");
            Equal(true, service.ChangePassword("never-persist-this", "never-persist-this").Succeeded, "demo password update");
            var path = Path.Combine(root, "Settings", "demo-ledger.json");
            Equal(false, File.ReadAllText(path).Contains("never-persist-this", StringComparison.Ordinal), "password text is not persisted");
            File.WriteAllText(path, "{ damaged");
            var recovered = repository.Load();
            Equal(511, recovered.Balance, "demo ledger restores latest backup");
            Equal(true, File.ReadAllText(path).Contains("Balance", StringComparison.Ordinal), "recovery repairs primary json");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void TestDemoLedger()
    {
        var repository = new MemoryDemoLedgerRepository();
        var service = new DemoLedgerService(repository, TimeProvider.System);
        Equal(500, service.Current.Balance, "demo ledger default balance");
        Equal(true, service.TopUp(200).Succeeded, "demo top up succeeds");
        Equal(true, service.ApplyPromoCode(" brwelcome ").Succeeded, "promo succeeds");
        Equal(false, service.ApplyPromoCode("BRWELCOME").Succeeded, "promo is single-use");
        Equal(true, service.BuyCoinPack("500 BR", 500, 149).Succeeded, "coin package purchase succeeds");
        Equal(1301, service.Current.Balance, "coin package debits and credits exactly");
        Equal(true, service.Purchase("skin-1", "Skin", 300).Succeeded, "purchase succeeds");
        Equal(false, service.Purchase("skin-1", "Skin", 300).Succeeded, "duplicate purchase rejected");
        Equal(false, service.Purchase("expensive", "Expensive", 1002).Succeeded, "insufficient funds rejected");
        Equal(true, service.PurchaseBattlePass(249).Succeeded, "battle pass purchase succeeds");
        Equal(false, service.PurchaseBattlePass(249).Succeeded, "battle pass duplicate rejected");
        Equal(true, service.ChangePassword("demo-only-password", "demo-only-password").Succeeded, "demo password change succeeds");
        Equal(false, service.ChangePassword("demo-only-password", "mismatch").Succeeded, "password mismatch rejected");
        Equal(true, service.BeginEmailChange("new@example.test").Succeeded, "email demo code issued");
        Equal(false, service.ConfirmEmailChange("000000").Succeeded, "invalid email code rejected");
        Equal(true, service.ConfirmEmailChange("246810").Succeeded, "email code accepted");
        Equal("new@example.test", service.Current.Account.Email, "email update persisted");
        Equal(true, service.BeginPhoneChange("+1 202 555 0144").Succeeded, "phone demo code issued");
        Equal(true, service.ConfirmPhoneChange("135790").Succeeded, "phone code accepted");
        Equal(true, service.SetTwoFactor(true).Succeeded, "two factor enabled");
        Equal(4, service.Current.Account.RecoveryCodes.Count, "recovery codes created");
        Equal(true, service.MarkNotificationRead("welcome").Succeeded, "notification can be marked read");
        Equal(true, service.CreateSupportTicket("Техническая проблема", "Не запускается демо-сборка", null).Succeeded, "support ticket created");
        Equal(null, service.Current.SupportTickets[0].AttachmentName, "ticket without file keeps no attachment name");
        Equal(true, service.LogoutOtherSessions().Succeeded, "other demo sessions ended");
        Equal(1, service.Current.Sessions.Count, "only current session remains");
        Equal(true, service.Current.Activity.Count > 0, "activity is recorded");
        Equal(752, service.Current.Balance, "ledger balance");
        Equal(service.Current.Balance, repository.Saved!.Balance, "successful operations persisted");
    }

    private static void TestSupportAttachmentsPersistLocally()
    {
        var root = Path.Combine(Path.GetTempPath(), "BloodrusherSupportTests", Guid.NewGuid().ToString("N"));
        var paths = new TestAppPaths(root);
        Directory.CreateDirectory(root);
        var source = Path.Combine(root, "launcher.log");
        var image = Path.Combine(root, "screen.png");
        var video = Path.Combine(root, "capture.mp4");
        File.WriteAllText(source, "demo log attachment");
        File.WriteAllBytes(image, new byte[] { 1, 2, 3 });
        File.WriteAllBytes(video, new byte[] { 4, 5, 6 });
        try
        {
            var ledgerRepository = new JsonDemoLedgerRepository(paths);
            var attachmentRepository = new JsonDemoSupportAttachmentRepository(paths);
            var service = new DemoLedgerService(ledgerRepository, TimeProvider.System, attachmentRepository);
            var draft = new DemoSupportTicketDraft(
                "Crash on startup", "Техническая проблема", "После нажатия кнопки запуска лаунчер закрывается.",
                ["Открыть лаунчер", "Нажать «Играть»"], "Игра запускается", "Лаунчер закрывается",
                "Каждый раз", "Высокое",
                new DemoSupportTechnicalInfo("1.0", "Developer", "Windows test", "1920×1080", "Кровавая", DateTimeOffset.UtcNow));
            var created = service.CreateSupportTicket(draft, [source, image, video]);
            Equal(true, created.Succeeded, "structured support ticket created");
            var ticket = created.State.SupportTickets[0];
            Equal(2, ticket.ReproductionSteps.Count, "support reproduction steps persisted");
            Equal(3, ticket.Attachments.Count, "log image and video attachments recorded");
            Equal("launcher.log", ticket.Attachments[0].FileName, "original attachment name recorded");
            Equal("text/plain", ticket.Attachments[0].MediaType, "log media type retained");
            Equal("image/png", ticket.Attachments[1].MediaType, "image media type retained");
            Equal("video/mp4", ticket.Attachments[2].MediaType, "video media type retained");
            foreach (var attachment in ticket.Attachments)
                Equal(true, File.Exists(Path.Combine(paths.RootDirectory, "Support", attachment.RelativePath)),
                    "support attachment copied into local data");
            Equal("demo log attachment", File.ReadAllText(Path.Combine(paths.RootDirectory, "Support", ticket.Attachments[0].RelativePath)),
                "stored log content preserved");
            Equal("Игра запускается", ticket.ExpectedResult, "expected result persists");
            Equal("Windows test", ticket.TechnicalInfo!.WindowsVersion, "automatic Windows metadata persists");
            Equal("Кровавая", ticket.TechnicalInfo.Theme, "active theme metadata persists");

            var restarted = new DemoLedgerService(ledgerRepository, TimeProvider.System, attachmentRepository);
            Equal(1, restarted.Current.SupportTickets.Count, "support ticket survives restart");
            Equal(ticket.Id, restarted.Current.SupportTickets[0].Id, "support ticket number survives restart");
            Equal(3, restarted.Current.SupportTickets[0].Attachments.Count, "attachment metadata survives restart");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void TestDemoPromoExpiryAndPersistence()
    {
        var repository = new MemoryDemoLedgerRepository();
        var service = new DemoLedgerService(repository, TimeProvider.System);
        var initialBalance = service.Current.Balance;
        Equal(false, service.ApplyPromoCode("OLDBLOOD").Succeeded, "expired promo rejected");
        Equal(initialBalance, service.Current.Balance, "expired promo leaves balance unchanged");
        Equal(true, service.ApplyPromoCode(" brwelcome ").Succeeded, "valid promo normalized and applied");
        Equal(false, service.ApplyPromoCode("BRWELCOME").Succeeded, "valid promo cannot be reused");
        Equal(750, service.Current.Balance, "promo reward credited once");
        Equal(1, service.Current.PromoActivations.Count, "promo activation recorded");
        Equal("BRWELCOME", service.Current.PromoActivations[0].Code, "normalized promo saved in history");
        Equal(250, service.Current.PromoActivations[0].BrReward, "promo reward amount saved");
        var restarted = new DemoLedgerService(repository, TimeProvider.System);
        Equal(750, restarted.Current.Balance, "promo balance survives restart");
        Equal(1, restarted.Current.PromoActivations.Count, "promo history survives restart");
        Equal(false, restarted.ApplyPromoCode("BRWELCOME").Succeeded, "used promo remains blocked after restart");
    }

    private sealed class MemoryDemoCommerceRepository : IDemoCommerceRepository
    {
        public DemoCommerceSnapshot? Saved { get; private set; }
        public DemoCommerceSnapshot Load() => Saved ?? DemoCommerceSnapshot.Default;
        public void Save(DemoCommerceSnapshot snapshot) => Saved = snapshot;
    }

    private static async Task TestDemoCommerceLifecycle()
    {
        var repository = new MemoryDemoCommerceRepository();
        var catalog = new DemoProductCatalog();
        var purchases = new DemoPurchaseService();
        var ledger = new DemoLedgerService(new MemoryDemoLedgerRepository(), TimeProvider.System);
        var orders = new DemoOrderService(repository, catalog, purchases, ledger, TimeProvider.System);
        var provider = new DemoPaymentProvider(TimeProvider.System, new DemoPaymentConfiguration());
        var checkout = new DemoCheckoutService(catalog, orders, provider, ledger);

        Equal("249 ₽", StorePrice.Format(catalog.Find("pass-season-1")!.AmountDueMinorUnits, "RUB"),
            "catalog stores battle pass in rubles");
        Equal(true, catalog.Products.All(x => x.CurrencyCode == "RUB" && x.PriceMinorUnits > 0),
            "all store products use positive RUB prices");
        var created = checkout.CreateOrder("pass-season-1");
        Equal(true, created.Succeeded, "checkout creates order from catalog");
        Equal(DemoOrderStatus.Created, created.Value!.Status, "new order status");
        var pending = await checkout.BeginPaymentAsync(created.Value.Id, "sbp");
        Equal(true, pending.Succeeded, "demo SBP intent begins");
        Equal(DemoOrderStatus.Pending, pending.Value!.Status, "payment attempt is pending");
        var paid = await checkout.SimulatePaymentAsync(pending.Value.Id, pending.Value.PaymentAttemptId!, DemoPaymentOutcome.Succeed);
        Equal(true, paid.Succeeded, "demo successful payment");
        Equal(DemoOrderStatus.Paid, paid.Value!.Status, "paid order status");
        Equal(1, checkout.Purchases.Count, "successful payment records one local purchase");
        var repeated = await checkout.SimulatePaymentAsync(paid.Value.Id, paid.Value.PaymentAttemptId!, DemoPaymentOutcome.Succeed);
        Equal(true, repeated.Succeeded, "payment completion is idempotent");
        Equal(1, checkout.Purchases.Count, "idempotent completion does not duplicate purchase");
        Equal(false, checkout.CreateOrder("pass-season-1").Succeeded, "purchased product cannot be ordered twice");

        var balanceBeforeCoinOrder = checkout.BrBalance;
        var coinOrder = checkout.CreateOrder("coins-500").Value!;
        Equal(500, coinOrder.BrAmount, "coin order stores BR grant amount");
        var coinAttempt = await checkout.BeginPaymentAsync(coinOrder.Id, "sbp");
        var coinPaid = await checkout.SimulatePaymentAsync(coinOrder.Id, coinAttempt.Value!.PaymentAttemptId!, DemoPaymentOutcome.Succeed);
        Equal(true, coinPaid.Succeeded, "coin package demo payment succeeds");
        Equal(balanceBeforeCoinOrder + 500, checkout.BrBalance, "paid coin order credits BR");
        var coinRepeated = await checkout.SimulatePaymentAsync(coinOrder.Id, coinAttempt.Value.PaymentAttemptId!, DemoPaymentOutcome.Succeed);
        Equal(true, coinRepeated.Succeeded, "coin order completion is idempotent");
        Equal(balanceBeforeCoinOrder + 500, checkout.BrBalance, "repeated coin completion does not duplicate BR");
        Equal(500, checkout.FindOrder(coinOrder.Id)!.BrAmount, "coin grant is kept in order history");

        var failedOrder = checkout.CreateOrder("priv-vip").Value!;
        var failedAttempt = await checkout.BeginPaymentAsync(failedOrder.Id, "sbp");
        var balanceBeforeFailedOrder = checkout.BrBalance;
        var failed = await checkout.SimulatePaymentAsync(failedOrder.Id, failedAttempt.Value!.PaymentAttemptId!, DemoPaymentOutcome.Fail);
        Equal(DemoOrderStatus.Failed, failed.Value!.Status, "failed payment status");
        Equal(balanceBeforeFailedOrder, checkout.BrBalance, "failed payment does not change BR balance");
        var retry = await checkout.RetryAsync(failedOrder.Id, "sbp");
        Equal(true, retry.Succeeded, "failed order can retry");
        Equal(false, string.Equals(failedAttempt.Value.PaymentAttemptId, retry.Value!.PaymentAttemptId, StringComparison.Ordinal),
            "retry receives a unique payment attempt id");
        Equal(4, repository.Saved!.Attempts.Count, "each provider attempt is persisted");
        var restartedOrders = new DemoOrderService(repository, catalog, purchases, ledger, TimeProvider.System);
        Equal(DemoOrderStatus.Failed, restartedOrders.Current.Orders.First(x => x.Id == failedOrder.Id).Status,
            "in-flight local demo order is recovered after app restart");
    }

    private sealed class MemoryDemoLedgerRepository : IDemoLedgerRepository
    {
        public DemoLedger? Saved { get; private set; }
        public DemoLedger Load() => Saved ?? DemoLedger.Default;
        public void Save(DemoLedger ledger) => Saved = ledger;
    }

    [STAThread]
    private static void Main()
    {
        TestArchitectureBoundaries();
        TestCraftingInventoryMechanics();
        TestCraftingRecipeMatching();
        TestCaptchaCatalogHoeRecipes();
        TestFileLoggerUsesGeneralLogName();
        TestPageLifecycleCoordinator().GetAwaiter().GetResult();
        TestPageLifecycleCancelsInFlightActivation().GetAwaiter().GetResult();
        TestEditorImagePathsStayInsideAssetDirectory();
        TestMinecraftSkinHeaderValidation();
        TestPageViewCacheOwnership();
        TestFeatureViewModelState();
        TestAccountScrollRouting();
        TestDemoLedger();
        TestDemoPromoExpiryAndPersistence();
        TestSupportAttachmentsPersistLocally();
        TestDemoLedgerPersistence();
        TestDemoCommerceLifecycle().GetAwaiter().GetResult();

        // Verify the new application foundation can be composed without WPF views.
        var viewModel = new TestViewModel();
        Equal(false, viewModel.IsBusy, "view model initial busy state");
        viewModel.IsBusy = true;
        Equal(true, viewModel.IsBusy, "view model observable busy state");
        viewModel.IsBusy = false;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure();
        using (var serviceProvider = services.BuildServiceProvider())
        {
            var paths = serviceProvider.GetRequiredService<IAppPaths>();
            var expectedRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Bloodrusher",
                "Launcher");
            Equal(expectedRoot, paths.RootDirectory, "centralized application data root");
            Equal(Path.Combine(expectedRoot, "Characters"), paths.CharactersDirectory,
                "legacy character data path remains unchanged");

            var logger = serviceProvider.GetRequiredService<ILoggerFactory>()
                .CreateLogger("ArchitectureSmokeTest");
            logger.LogInformation("Dependency injection and file logging smoke check passed.");
        }

        // Verify character persistence, business rules and backup recovery.
        TestCharacterService();
        TestLauncherSettings();
        TestIndependentCharacterSelectors(new CharacterService(
            new JsonCharacterRepository(new TestAppPaths(Path.Combine(
                Path.GetTempPath(), "BloodrusherSelectorStateTest", Guid.NewGuid().ToString("N"))))));

        Equal(0.98, ResponsiveMetrics.GetCardScale(false), "idle card scale");
        Equal(1.0, ResponsiveMetrics.GetCardScale(true), "hover card scale");
        Equal(1.0, ResponsiveMetrics.GetCardScale(true, false), "disabled card scale");
        Equal(.07, ResponsiveMetrics.ParallaxTravelFraction, "parallax travel fraction");
        Equal(.51, ResponsiveMetrics.ParallaxStrength, "parallax strength");
        Equal(1.03, ResponsiveMetrics.ArtworkScale, "initial artwork scale");
        Equal(1.02, ResponsiveMetrics.ArtworkHoverScale, "hover artwork scale");
        Near(1.785, Math.Abs(ResponsiveMetrics.GetParallaxOffset(0.0, 100.0)), "left-edge parallax travel");
        Equal(0.0, ResponsiveMetrics.GetParallaxOffset(.5, 100.0), "center parallax travel");
        Near(1.785, Math.Abs(ResponsiveMetrics.GetParallaxOffset(1.0, 100.0)), "right-edge parallax travel");
        Equal(0.0, ResponsiveMetrics.GetParallaxOffset(double.NaN, 100.0), "invalid pointer fallback");
        Equal(true, ResponsiveMetrics.ShouldStackColumns(899), "compact columns");
        Equal(false, ResponsiveMetrics.ShouldStackColumns(900), "wide columns");
        Equal(1, ResponsiveMetrics.GetGridColumns(600, 4, 2, 1), "narrow grid");
        Equal(2, ResponsiveMetrics.GetGridColumns(800, 4, 2, 1), "compact grid");
        Equal(4, ResponsiveMetrics.GetGridColumns(1200, 4, 2, 1), "wide grid");
        Equal(1.0, ResponsiveMetrics.GetTypographyScale(0, 0, 1600, 900, .9, 1.16), "unmeasured scale");
        Equal(.9, ResponsiveMetrics.GetTypographyScale(800, 450, 1600, 900, .9, 1.16), "minimum scale");
        Equal(1.16, ResponsiveMetrics.GetTypographyScale(2400, 1400, 1600, 900, .9, 1.16), "maximum scale");

        var defaults = MinecraftSkinViewerState.Default.Normalize();
        Equal(1.0, defaults.ZoomFactor, "default zoom");
        Equal(-18.0, defaults.YawAngle, "default yaw");
        Equal(0.0, defaults.PitchAngle, "default pitch");

        var normalized = new MinecraftSkinViewerState(double.NaN, 540, 120).Normalize();
        Equal(1.0, normalized.ZoomFactor, "non-finite zoom fallback");
        Equal(-180.0, normalized.YawAngle, "wrapped yaw");
        Equal(75.0, normalized.PitchAngle, "clamped pitch");

        // Prepare the expensive pixel meshes on a worker and ensure every
        // Freezable resource can cross to the UI dispatcher safely.
        var classicSkin = CreateSkin();
        var preparedClassic = Task.Run(() => PreparedMinecraftSkin.Prepare(classicSkin)).GetAwaiter().GetResult();
        Equal("classic", preparedClassic.ModelType, "prepared classic skin detection");
        Equal(6, preparedClassic.Parts.Count, "six prepared model parts");
        Equal(true, preparedClassic.Parts.SelectMany(part => part.Faces).All(face => face.Geometry.IsFrozen),
            "all prepared geometry is frozen");
        Equal(true, preparedClassic.Parts.SelectMany(part => part.Faces).All(face => face.Material.IsFrozen),
            "all prepared materials are frozen");

        var viewer = new MinecraftSkinViewer(preparedClassic);
        Equal("classic", viewer.ModelType, "classic skin detection");
        Equal(6, viewer.RenderedPartCount, "six player model parts");
        Equal(64, viewer.SkinSource!.PixelWidth, "initial texture width");
        Equal(64, viewer.SkinSource.PixelHeight, "initial texture height");

        viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, viewer));
        Equal(true, viewer.IsViewerRunning, "viewer starts when loaded");
        viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, viewer));
        Equal(true, viewer.IsViewerRunning, "duplicate loaded event does not create a second lifecycle");
        viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent, viewer));
        Equal(false, viewer.IsViewerRunning, "viewer stops when unloaded");
        viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent, viewer));
        Equal(false, viewer.IsViewerRunning, "duplicate unloaded event remains stopped");

        // Page navigation releases the live WPF viewer. Returning to the
        // profile creates a different viewer from the same immutable preparation.
        var firstViewer = viewer;
        var firstHost = new Border { Child = firstViewer };
        var firstPage = new StackPanel();
        firstPage.Children.Add(firstHost);
        firstPage.Children.Remove(firstHost);
        firstHost.Child = null;
        var secondViewer = new MinecraftSkinViewer(preparedClassic);
        var secondHost = new Border { Child = secondViewer };
        var secondPage = new StackPanel();
        secondPage.Children.Add(secondHost);
        Equal(false, ReferenceEquals(firstViewer, secondViewer), "new viewer instance after page navigation");
        Equal(true, ReferenceEquals(preparedClassic.Skin, secondViewer.SkinSource), "prepared bitmap reused");
        Equal(6, secondViewer.RenderedPartCount, "new viewer receives all prepared body parts");

        var snapshot = new MinecraftSkinViewerState(1.12, 151, -42).Normalize();
        viewer.RestoreViewState(snapshot);
        var restored = viewer.CaptureViewState();
        Equal(snapshot.ZoomFactor, restored.ZoomFactor, "restored zoom");
        Equal(snapshot.YawAngle, restored.YawAngle, "restored yaw");
        Equal(snapshot.PitchAngle, restored.PitchAngle, "restored pitch");

        viewer.SetZoomFactor(double.NaN);
        Equal(1.0, viewer.ZoomFactor, "invalid zoom fallback");

        var slimBitmap = CreateSkin(slim: true);
        var slimSkin = Task.Run(() => PreparedMinecraftSkin.Prepare(slimBitmap)).GetAwaiter().GetResult();
        viewer.LoadPreparedSkin(slimSkin);
        Equal("slim", viewer.ModelType, "slim skin detection");
        Equal(6, viewer.RenderedPartCount, "six parts after skin swap");

        for (var i = 0; i < 10; i++)
        {
            var nextBitmap = CreateSkin(slim: i % 2 == 0);
            var nextPrepared = Task.Run(() => PreparedMinecraftSkin.Prepare(nextBitmap)).GetAwaiter().GetResult();
            viewer.LoadPreparedSkin(nextPrepared);
            Equal(6, viewer.RenderedPartCount, $"stable part count after prepared swap {i}");
        }

        var lastValidSkin = viewer.SkinSource;
        var lastValidModelType = viewer.ModelType;
        Throws<ArgumentException>(() => viewer.LoadSkin(CreateSkin(32, 64)), "reject invalid dimensions");
        Equal(lastValidSkin, viewer.SkinSource, "failed skin load preserves current texture");
        Equal(lastValidModelType, viewer.ModelType, "failed skin load preserves current model type");
        Equal(6, viewer.RenderedPartCount, "failed skin load preserves current geometry");

        Console.WriteLine("All responsive, viewer-state, skin validation and WPF 3D model smoke checks passed.");
    }
}
