using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Supermarket.WPF.Images;

// Cache thumbnail chỉ sống trong ShoppingViewModel của phiên; hash nội dung tránh giữ ảnh cũ khi Admin đổi ảnh.
internal sealed class ShoppingImageCache
{
    private const int Capacity = 64;
    private readonly Dictionary<string, BitmapSource?> _images = new();
    private readonly Queue<string> _keys = new();
    private readonly object _gate = new();

    internal Task<IReadOnlyDictionary<int, BitmapSource?>> PrepareAsync(
        IEnumerable<(int ProductId, byte[]? Data)> rows, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var result = new Dictionary<int, BitmapSource?>();
        foreach (var (productId, data) in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (data is null || data.Length == 0 || data.Length > ProductImageProcessor.MaxStoredBytes)
            {
                result[productId] = null;
                continue;
            }
            var key = Convert.ToHexString(SHA256.HashData(data));
            lock (_gate)
            {
                if (!_images.TryGetValue(key, out var image))
                {
                    image = ProductImageProcessor.TryCreatePreview(data, decodePixelWidth: 256);
                    if (_keys.Count == Capacity) _images.Remove(_keys.Dequeue());
                    _keys.Enqueue(key);
                    _images.Add(key, image);
                }
                result[productId] = image;
            }
        }
        return (IReadOnlyDictionary<int, BitmapSource?>)result;
    }, cancellationToken);
}
