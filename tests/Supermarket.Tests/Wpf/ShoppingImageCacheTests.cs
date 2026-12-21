using System.Windows.Media;
using System.Windows.Media.Imaging;
using Supermarket.WPF.Images;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ShoppingImageCacheTests
{
    [Xunit.Fact]
    public async Task ThumbnailsAreBoundedFrozenAndReusedByContentRatherThanArrayReference()
    {
        byte[] first = [];
        byte[] changed = [];
        WpfTestHost.Run(() =>
        {
            first = CreateImage(100);
            changed = CreateImage(200);
        });
        var cache = new ShoppingImageCache();
        var images = await cache.PrepareAsync([(1, first), (2, new byte[] { 1, 2, 3 }), (3, null)],
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.NotNull(images[1]); Xunit.Assert.Equal(256, images[1]!.PixelWidth);
        Xunit.Assert.True(images[1]!.IsFrozen); Xunit.Assert.Null(images[2]); Xunit.Assert.Null(images[3]);
        var secondRead = await cache.PrepareAsync([(1, first.ToArray())], Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Same(images[1], secondRead[1]);
        var newContent = await cache.PrepareAsync([(1, changed)], Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.NotSame(images[1], newContent[1]);
        var anotherSession = await new ShoppingImageCache().PrepareAsync([(1, first)], Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.NotSame(images[1], anotherSession[1]);
    }

    internal static byte[] CreateImage(byte component)
    {
        var pixels = new byte[800 * 400 * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = component; pixels[i + 3] = 255; }
        var bitmap = BitmapSource.Create(800, 400, 96, 96, PixelFormats.Bgra32, null, pixels, 800 * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
