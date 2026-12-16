using System.Diagnostics;
using ControlDeck.Localization;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ControlDeck.Editor;

internal static class EditorImages
{
    public static BitmapImage? Read(string? encoded)
    {
        if (encoded is null) return null;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(encoded));
            using var source = stream.AsRandomAccessStream();
            var image = new BitmapImage();
            image.SetSource(source);
            return image;
        }
        catch (Exception error) { Debug.WriteLine(error); return null; }
    }

    public static async Task<string> Import(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 20 * 1024 * 1024) throw new LocalizedError("error.imageSize");
        using var input = stream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(input);
        if (decoder.PixelWidth < 1 || decoder.PixelHeight < 1 ||
            (long)decoder.PixelWidth * decoder.PixelHeight > 40_000_000)
            throw new LocalizedError("error.imageResolution");
        var scale = Math.Min(1.0, 96.0 / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var width = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale));
        var height = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale));
        var transform = new BitmapTransform { ScaledWidth = width, ScaledHeight = height, InterpolationMode = BitmapInterpolationMode.Fant };
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        using var target = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, target);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, width, height, 96, 96, pixels.DetachPixelData());
        await encoder.FlushAsync();
        using var result = new MemoryStream();
        using var encoded = target.GetInputStreamAt(0).AsStreamForRead();
        await encoded.CopyToAsync(result);
        return Convert.ToBase64String(result.ToArray());
    }
}
