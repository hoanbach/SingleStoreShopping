using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Imazen.WebP;
using Supermarket.WPF.Images;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ProductImageProcessorTests
{
    [Xunit.Fact]
    public void DetectFormatUsesImageSignatureInsteadOfExtension()
    {
        Xunit.Assert.Equal(ImageFormat.Jpeg, ProductImageProcessor.DetectFormat([0xFF, 0xD8, 0xFF]));
        Xunit.Assert.Equal(ImageFormat.Png, ProductImageProcessor.DetectFormat(
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Xunit.Assert.Equal(ImageFormat.WebP, ProductImageProcessor.DetectFormat(
            "RIFF"u8.ToArray().Concat(new byte[4]).Concat("WEBP"u8.ToArray()).ToArray()));
        Xunit.Assert.Equal(ImageFormat.Unknown, ProductImageProcessor.DetectFormat([0, 1, 2, 3]));
    }

    [Xunit.Fact]
    public async Task PrepareNormalizesJpegWithWebpExtensionAndCreatesPreview()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        // Ảnh mẫu gạo trong repository có đuôi .webp nhưng nội dung thực tế là JPEG.
        var original = CreateImageBytes(32, 24, jpeg: true);
        var path = TemporaryPath(".webp");
        try
        {
            await File.WriteAllBytesAsync(path, original, cancellationToken);
            var stored = await ProductImageProcessor.PrepareAsync(path, cancellationToken);
            Xunit.Assert.Equal(ImageFormat.Jpeg, ProductImageProcessor.DetectFormat(stored));
            WpfTestHost.Run(() =>
            {
                var preview = Xunit.Assert.IsType<BitmapImage>(ProductImageProcessor.TryCreatePreview(stored));
                Xunit.Assert.True(preview.IsFrozen);
                Xunit.Assert.Equal(32, preview.PixelWidth);
                Xunit.Assert.Equal(24, preview.PixelHeight);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Xunit.Fact]
    public async Task PrepareResizesLargePngAndKeepsWpfReadableBytes()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var original = CreateImageBytes(1600, 1200, jpeg: false);
        var path = TemporaryPath(".png");
        try
        {
            await File.WriteAllBytesAsync(path, original, cancellationToken);
            var stored = await ProductImageProcessor.PrepareAsync(path, cancellationToken);
            Xunit.Assert.Equal(ImageFormat.Png, ProductImageProcessor.DetectFormat(stored));
            Xunit.Assert.InRange(stored.Length, 1, ProductImageProcessor.MaxStoredBytes);
            WpfTestHost.Run(() =>
            {
                var preview = Xunit.Assert.IsType<BitmapImage>(ProductImageProcessor.TryCreatePreview(stored));
                Xunit.Assert.Equal(1200, preview.PixelWidth);
                Xunit.Assert.Equal(900, preview.PixelHeight);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Xunit.Fact]
    public async Task PrepareConvertsTrueWebpWithAlphaToWpfReadablePng()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        const int width = 32;
        const int height = 24;
        var rgba = new byte[width * height * 4];
        for (var index = 0; index < rgba.Length; index += 4)
        {
            rgba[index] = 210;
            rgba[index + 1] = 130;
            rgba[index + 2] = 50;
            rgba[index + 3] = (byte)(index == 0 ? 0 : 255);
        }
        var original = WebPEncoder.Encode(rgba, width, height, width * 4, WebPPixelFormat.Rgba,
            quality: 80);
        Xunit.Assert.Equal(ImageFormat.WebP, ProductImageProcessor.DetectFormat(original));

        var path = TemporaryPath(".webp");
        try
        {
            await File.WriteAllBytesAsync(path, original, cancellationToken);
            var stored = await ProductImageProcessor.PrepareAsync(path, cancellationToken);
            Xunit.Assert.Equal(ImageFormat.Png, ProductImageProcessor.DetectFormat(stored));
            WpfTestHost.Run(() =>
            {
                var preview = Xunit.Assert.IsType<BitmapImage>(ProductImageProcessor.TryCreatePreview(stored));
                Xunit.Assert.Equal(width, preview.PixelWidth);
                Xunit.Assert.Equal(height, preview.PixelHeight);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Xunit.Fact]
    public async Task PrepareRejectsUnsupportedContentAndOversizedFile()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var path = TemporaryPath(".jpg");
        try
        {
            await File.WriteAllBytesAsync(path, [1, 2, 3, 4], cancellationToken);
            await Xunit.Assert.ThrowsAsync<InvalidDataException>(() => ProductImageProcessor.PrepareAsync(path,
                cancellationToken));

            await File.WriteAllBytesAsync(path, new byte[ProductImageProcessor.MaxInputBytes + 1], cancellationToken);
            await Xunit.Assert.ThrowsAsync<InvalidDataException>(() => ProductImageProcessor.PrepareAsync(path,
                cancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Xunit.Fact]
    public async Task PrepareHonorsCancellationBeforeDecoding()
    {
        var path = TemporaryPath(".png");
        try
        {
            await File.WriteAllBytesAsync(path, CreateImageBytes(32, 24, jpeg: false),
                Xunit.TestContext.Current.CancellationToken);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                ProductImageProcessor.PrepareAsync(path, cancellation.Token));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Xunit.Fact]
    public void InvalidOrMissingDatabaseImageHasNoPreview()
    {
        WpfTestHost.Run(() =>
        {
            Xunit.Assert.Null(ProductImageProcessor.TryCreatePreview(null));
            Xunit.Assert.Null(ProductImageProcessor.TryCreatePreview([]));
            Xunit.Assert.Null(ProductImageProcessor.TryCreatePreview([0xFF, 0xD8, 0xFF, 0]));
        });
    }

    private static byte[] CreateImageBytes(int width, int height, bool jpeg)
    {
        byte[]? result = null;
        WpfTestHost.Run(() =>
        {
            var pixels = new byte[checked(width * height * 4)];
            for (var index = 0; index < pixels.Length; index += 4)
            {
                pixels[index] = 50;
                pixels[index + 1] = 130;
                pixels[index + 2] = 210;
                pixels[index + 3] = 255;
            }
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
                pixels, width * 4);
            BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder() : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            result = stream.ToArray();
        });
        return result!;
    }

    private static string TemporaryPath(string extension) =>
        Path.Combine(Path.GetTempPath(), $"supermarket-image-{Guid.NewGuid():N}{extension}");
}
