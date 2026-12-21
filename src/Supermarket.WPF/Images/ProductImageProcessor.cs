using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Imazen.WebP;

namespace Supermarket.WPF.Images;

/// <summary>Kiểm tra và chuẩn hóa ảnh trước khi lưu vào Products.ImageData.</summary>
public static class ProductImageProcessor
{
    public const int MaxInputBytes = 5 * 1024 * 1024;
    public const int MaxStoredBytes = 2 * 1024 * 1024;

    private const int MaxSourceEdge = 6000;
    private const long MaxSourcePixels = 24_000_000;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly int[] TargetEdges = [1200, 960, 720, 600];

    public static async Task<byte[]> PrepareAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!HasAllowedExtension(path))
            throw new InvalidDataException("Chỉ hỗ trợ ảnh JPG, JPEG, PNG hoặc WebP.");

        // Đọc có giới hạn ngay từ nguồn để tránh cấp phát quá lớn nếu file thay đổi sau khi mở.
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 81920, options: FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length == 0 || file.Length > MaxInputBytes)
            throw new InvalidDataException("Ảnh phải có dung lượng từ 1 byte đến 5 MB.");

        using var buffer = new MemoryStream((int)file.Length);
        var chunk = new byte[81920];
        while (true)
        {
            var read = await file.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;
            if (buffer.Length + read > MaxInputBytes)
                throw new InvalidDataException("Ảnh vượt quá 5 MB.");
            buffer.Write(chunk, 0, read);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var source = buffer.ToArray();
        var format = DetectFormat(source);
        if (format == ImageFormat.Unknown)
            throw new InvalidDataException("Nội dung file không phải ảnh JPG, PNG hoặc WebP hợp lệ.");

        return await Task.Run(() => Optimize(source, format, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Trả về null khi ảnh trong database trống hoặc hỏng để View dùng ảnh mặc định.</summary>
    public static BitmapSource? TryCreatePreview(byte[]? imageData, int decodePixelWidth = 0)
    {
        if (imageData is null || imageData.Length == 0 || imageData.Length > MaxStoredBytes ||
            DetectFormat(imageData) is not (ImageFormat.Jpeg or ImageFormat.Png))
            return null;

        try
        {
            // Đọc kích thước từ header trước khi yêu cầu WIC nạp toàn bộ pixel của ảnh trong DB.
            using var probe = new MemoryStream(imageData, writable: false);
            var frame = BitmapDecoder.Create(probe, BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnDemand).Frames[0];
            if (!HasSafeDimensions(frame.PixelWidth, frame.PixelHeight))
                return null;

            using var stream = new MemoryStream(imageData, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            if (decodePixelWidth > 0) image.DecodePixelWidth = Math.Min(decodePixelWidth, frame.PixelWidth);
            image.EndInit();
            if (!HasSafeDimensions(image.PixelWidth, image.PixelHeight))
                return null;
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is ArgumentException or FileFormatException or IOException or
            InvalidOperationException or NotSupportedException or COMException)
        {
            return null;
        }
    }

    internal static ImageFormat DetectFormat(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return ImageFormat.Jpeg;
        if (data.Length >= 8 && data[..8].SequenceEqual(PngSignature))
            return ImageFormat.Png;
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) &&
            data.Slice(8, 4).SequenceEqual("WEBP"u8))
            return ImageFormat.WebP;
        return ImageFormat.Unknown;
    }

    private static bool HasAllowedExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] Optimize(byte[] source, ImageFormat format, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new MemoryStream(source, writable: false);
            BitmapSource bitmap;
            var outputFormat = format;
            if (format == ImageFormat.WebP)
            {
                // WPF trên máy phát triển không có WIC WebP; giải mã một lần rồi lưu PNG/JPEG để mọi View đọc được.
                if (!WebPInfo.TryGetSize(source, out var width, out var height) ||
                    !HasSafeDimensions(width, height))
                    throw new InvalidDataException("Kích thước hoặc nội dung ảnh WebP không hợp lệ.");
                var info = WebPInfo.GetImageInfo(source);
                if (info.HasAnimation)
                    throw new InvalidDataException("Ảnh WebP động chưa được hỗ trợ cho sản phẩm.");
                cancellationToken.ThrowIfCancellationRequested();
                var pixels = WebPDecoder.Decode(source, out width, out height, WebPPixelFormat.Bgra);
                if (!HasSafeDimensions(width, height) || pixels.Length != checked(width * height * 4))
                    throw new InvalidDataException("Nội dung ảnh WebP không hợp lệ.");
                bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
                    pixels, width * 4);
                outputFormat = info.HasAlpha ? ImageFormat.Png : ImageFormat.Jpeg;
            }
            else
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnDemand);
                bitmap = decoder.Frames[0];
            }

            if (!HasSafeDimensions(bitmap.PixelWidth, bitmap.PixelHeight))
                throw new InvalidDataException("Kích thước ảnh vượt giới hạn cho phép.");

            foreach (var edge in TargetEdges)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var longest = Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
                var scale = Math.Min(1d, (double)edge / longest);
                BitmapSource resized = scale == 1d
                    ? bitmap
                    : new TransformedBitmap(bitmap, new ScaleTransform(scale, scale));
                BitmapEncoder encoder = outputFormat == ImageFormat.Png
                    ? new PngBitmapEncoder()
                    : new JpegBitmapEncoder { QualityLevel = 85 };
                encoder.Frames.Add(BitmapFrame.Create(resized));
                using var output = new MemoryStream();
                encoder.Save(output);
                cancellationToken.ThrowIfCancellationRequested();
                if (output.Length <= MaxStoredBytes)
                    return output.ToArray();
            }
        }
        catch (Exception error) when (error is ArgumentException or FileFormatException or IOException or
            NotSupportedException or COMException)
        {
            throw new InvalidDataException("Không thể đọc hoặc xử lý nội dung ảnh.", error);
        }

        throw new InvalidDataException("Ảnh sau tối ưu vẫn vượt quá 2 MB.");
    }

    private static bool HasSafeDimensions(int width, int height) =>
        width > 0 && height > 0 && width <= MaxSourceEdge && height <= MaxSourceEdge &&
        (long)width * height <= MaxSourcePixels;
}

internal enum ImageFormat
{
    Unknown,
    Jpeg,
    Png,
    WebP
}
