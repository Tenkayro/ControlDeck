using ControlDeck.Localization;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ControlDeck.Deck;

internal static class DeckImages
{
    public static async Task<string> Import(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 20 * 1024 * 1024) throw new LocalizedError("error.imageSize");
        using var input = stream.AsRandomAccessStream();
        return await Thumbnail(input, 96);
    }

    internal static async Task<string> Thumbnail(IRandomAccessStream input, int size)
    {
        if (input.Size > 20 * 1024 * 1024) throw new LocalizedError("error.imageSize");
        var decoder = await BitmapDecoder.CreateAsync(input);
        if (decoder.PixelWidth < 1 || decoder.PixelHeight < 1 ||
            (long)decoder.PixelWidth * decoder.PixelHeight > 40_000_000)
            throw new LocalizedError("error.imageResolution");
        var scale = Math.Min(1.0, (double)size / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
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
