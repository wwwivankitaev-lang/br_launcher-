using Bloodrusher.Application.Abstractions;
using Bloodrusher.Application.Demo;

namespace Bloodrusher.Infrastructure.Storage;

/// <summary>Copies support attachments into a ticket-specific local AppData directory.</summary>
public sealed class JsonDemoSupportAttachmentRepository : IDemoSupportAttachmentRepository
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp",
        ".mp4", ".mov", ".webm", ".avi", ".mkv",
        ".log", ".txt", ".zip"
    };

    private readonly string root;

    public JsonDemoSupportAttachmentRepository(IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        root = Path.Combine(paths.RootDirectory, "Support", "Tickets");
    }

    public IReadOnlyList<DemoSupportAttachment> Save(string ticketId, IReadOnlyList<string> sourceFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ticketId);
        ArgumentNullException.ThrowIfNull(sourceFiles);
        if (sourceFiles.Count > 10)
            throw new InvalidDataException("Можно приложить не более 10 файлов.");

        var destination = TicketDirectory(ticketId);
        var saved = new List<DemoSupportAttachment>();
        long totalBytes = 0;
        try
        {
            for (var index = 0; index < sourceFiles.Count; index++)
            {
                var source = Path.GetFullPath(sourceFiles[index]);
                var info = new FileInfo(source);
                if (!info.Exists)
                    throw new FileNotFoundException("Файл вложения не найден.", source);
                if (!AllowedExtensions.Contains(info.Extension))
                    throw new InvalidDataException("Этот тип вложения не поддерживается: " + info.Extension);
                if (info.Length > 20L * 1024 * 1024)
                    throw new InvalidDataException("Размер одного вложения не должен превышать 20 МБ.");
                totalBytes += info.Length;
                if (totalBytes > 100L * 1024 * 1024)
                    throw new InvalidDataException("Общий размер вложений не должен превышать 100 МБ.");

                Directory.CreateDirectory(destination);
                var safeName = SafeFileName(info.Name);
                var storedName = $"{index + 1:00}_{safeName}";
                var target = Path.Combine(destination, storedName);
                File.Copy(source, target, overwrite: false);
                saved.Add(new DemoSupportAttachment(
                    info.Name,
                    Path.GetRelativePath(Path.GetDirectoryName(root)!, target).Replace('\\', '/'),
                    info.Length,
                    ContentType(info.Extension)));
            }
            return saved;
        }
        catch
        {
            Delete(ticketId);
            throw;
        }
    }

    public void Delete(string ticketId)
    {
        if (string.IsNullOrWhiteSpace(ticketId)) return;
        var directory = TicketDirectory(ticketId);
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    private string TicketDirectory(string ticketId)
    {
        if (ticketId.Length > 64 || ticketId.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new InvalidDataException("Некорректный номер обращения.");
        var directory = Path.GetFullPath(Path.Combine(root, ticketId));
        var prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        if (!directory.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Путь вложения выходит за каталог обращений.");
        return directory;
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string(name.Where(ch => !invalid.Contains(ch) && !char.IsControl(ch)).ToArray()).Trim();
        if (safe.Length == 0) return "attachment";
        return safe.Length > 120 ? safe[^120..] : safe;
    }

    private static string ContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".mp4" => "video/mp4",
        ".mov" => "video/quicktime",
        ".webm" => "video/webm",
        ".avi" => "video/x-msvideo",
        ".mkv" => "video/x-matroska",
        ".log" or ".txt" => "text/plain",
        ".zip" => "application/zip",
        _ => "application/octet-stream"
    };
}
