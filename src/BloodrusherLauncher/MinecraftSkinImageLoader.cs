using System.IO;
using System.Windows.Media.Imaging;
using Bloodrusher.Application.Characters;

namespace BloodrusherLauncher;

internal static class MinecraftSkinImageLoader
{
    internal static BitmapSource LoadLocalSkin(string path)
    {
        using var file = File.OpenRead(path);
        MinecraftSkinPngValidator.ValidateHeader(file);

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        bitmap.StreamSource = file;
        bitmap.EndInit();
        bitmap.Freeze();

        if (bitmap.PixelWidth != 64 || bitmap.PixelHeight != 64)
            throw new InvalidDataException("Скин Minecraft Java должен иметь размер 64×64 пикселя.");

        return bitmap;
    }
}
