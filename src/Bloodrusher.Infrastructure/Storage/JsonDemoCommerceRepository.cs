using System.Text.Json;
using System.Text.Json.Serialization;
using Bloodrusher.Application.Abstractions;
using Bloodrusher.Application.Commerce;

namespace Bloodrusher.Infrastructure.Storage;

/// <summary>Atomic, versioned order and purchase persistence with last-known-good recovery.</summary>
public sealed class JsonDemoCommerceRepository : IDemoCommerceRepository
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string path;
    private readonly string backupPath;

    public JsonDemoCommerceRepository(IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        path = Path.Combine(paths.SettingsDirectory, "orders.json");
        backupPath = path + ".bak";
    }

    public DemoCommerceSnapshot Load()
    {
        if (!File.Exists(path) && !File.Exists(backupPath))
            return DemoCommerceSnapshot.Default;

        if (File.Exists(path))
        {
            try { return Read(path); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                if (!File.Exists(backupPath)) throw new InvalidDataException("Файл заказов повреждён.", exception);
            }
        }

        try
        {
            var recovered = Read(backupPath);
            var recoveryPath = path + ".recovery.tmp";
            try { File.Copy(backupPath, recoveryPath, true); File.Move(recoveryPath, path, true); }
            finally { if (File.Exists(recoveryPath)) File.Delete(recoveryPath); }
            return recovered;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            throw new InvalidDataException("Основной файл и резервная копия заказов повреждены или восстановить их не удалось.", exception);
        }
    }

    public void Save(DemoCommerceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(snapshot.Normalize(), Options));
            if (!File.Exists(path))
                File.Move(temporaryPath, path);
            else
            {
                try { File.Replace(temporaryPath, path, backupPath, ignoreMetadataErrors: true); }
                catch (PlatformNotSupportedException)
                {
                    File.Copy(path, backupPath, true);
                    File.Move(temporaryPath, path, true);
                }
            }
        }
        finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
    }

    private static DemoCommerceSnapshot Read(string source)
    {
        var snapshot = JsonSerializer.Deserialize<DemoCommerceSnapshot>(File.ReadAllText(source), Options)
            ?? throw new InvalidDataException("Файл заказов не содержит данных.");
        return snapshot.Normalize();
    }
}
