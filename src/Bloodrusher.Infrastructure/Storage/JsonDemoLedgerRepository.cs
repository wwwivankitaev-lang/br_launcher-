using System.Text.Json;
using Bloodrusher.Application.Abstractions;
using Bloodrusher.Application.Demo;

namespace Bloodrusher.Infrastructure.Storage;

/// <summary>Versioned AppData JSON with atomic replacement and last-known-good recovery.</summary>
public sealed class JsonDemoLedgerRepository : IDemoLedgerRepository
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string path;
    private readonly string backup;

    public JsonDemoLedgerRepository(IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        path = Path.Combine(paths.SettingsDirectory, "demo-ledger.json");
        backup = path + ".bak";
    }

    public DemoLedger Load()
    {
        if (!File.Exists(path) && !File.Exists(backup)) return DemoLedger.Default;
        try { return Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            if (!File.Exists(backup)) throw new InvalidDataException("Данные демонстрационного аккаунта повреждены.", ex);
            var recovered = Read(backup);
            var temporary = path + ".recovery.tmp";
            try { File.Copy(backup, temporary, true); File.Move(temporary, path, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return recovered;
        }
    }

    public void Save(DemoLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(ledger.Normalize(), Options));
            if (File.Exists(path))
            {
                try { File.Replace(temporary, path, backup, true); }
                catch (PlatformNotSupportedException) { File.Copy(path, backup, true); File.Move(temporary, path, true); }
            }
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static DemoLedger Read(string file)
    {
        var ledger = JsonSerializer.Deserialize<DemoLedger>(File.ReadAllText(file), Options)
            ?? throw new InvalidDataException("Данные демонстрационного аккаунта пусты.");
        return ledger.Normalize();
    }
}
