using System.IO;

namespace Bloodrusher.Application.Characters;

/// <summary>
/// Validates the fixed Minecraft Java skin dimensions before an image decoder
/// allocates bitmap storage for untrusted PNG input.
/// </summary>
public static class MinecraftSkinPngValidator
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] HeaderChunkName = [(byte)'I', (byte)'H', (byte)'D', (byte)'R'];

    public static void ValidateHeader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("A readable, seekable PNG stream is required.", nameof(stream));

        var originalPosition = stream.Position;
        try
        {
            Span<byte> header = stackalloc byte[24];
            try
            {
                stream.ReadExactly(header);
            }
            catch (EndOfStreamException exception)
            {
                throw new InvalidDataException("Скин должен быть полноценным PNG-файлом 64×64.", exception);
            }

            if (!header[..8].SequenceEqual(PngSignature) ||
                System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) != 13 ||
                !header[12..16].SequenceEqual(HeaderChunkName))
                throw new InvalidDataException("Файл должен быть изображением PNG.");

            var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[16..20]);
            var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header[20..24]);
            if (width != 64 || height != 64)
                throw new InvalidDataException(
                    $"Скин Minecraft Java должен иметь размер 64×64 пикселя; получено {width}×{height}.");
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }
}
