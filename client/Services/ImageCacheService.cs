using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace DefectDetectionClient.Services
{
    public class ImageCacheService
    {
        private readonly Dictionary<string, BitmapImage> _cache;
        private readonly SemaphoreSlim _cacheLock;
        private readonly int _maxCacheSize;
        private readonly int _maxImageWidth;
        private readonly int _maxImageHeight;

        public ImageCacheService(int maxCacheSize = 50, int maxImageWidth = 800, int maxImageHeight = 600)
        {
            _cache = new Dictionary<string, BitmapImage>();
            _cacheLock = new SemaphoreSlim(1, 1);
            _maxCacheSize = maxCacheSize;
            _maxImageWidth = maxImageWidth;
            _maxImageHeight = maxImageHeight;
        }

        public async Task<BitmapImage?> GetImageAsync(string imagePath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                return null;
            }

            var cacheKey = imagePath.ToLowerInvariant();

            await _cacheLock.WaitAsync(cancellationToken);
            try
            {
                if (_cache.TryGetValue(cacheKey, out var cachedImage))
                {
                    return cachedImage;
                }
            }
            finally
            {
                _cacheLock.Release();
            }

            var bitmap = await Task.Run(() => LoadImageWithDownsampling(imagePath), cancellationToken);

            if (bitmap != null)
            {
                await _cacheLock.WaitAsync(cancellationToken);
                try
                {
                    if (_cache.Count >= _maxCacheSize)
                    {
                        _cache.Clear();
                    }
                    _cache[cacheKey] = bitmap;
                }
                finally
                {
                    _cacheLock.Release();
                }
            }

            return bitmap;
        }

        private BitmapImage? LoadImageWithDownsampling(string imagePath)
        {
            try
            {
                using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                
                bitmap.StreamSource = stream;
                bitmap.DecodePixelWidth = _maxImageWidth;
                bitmap.DecodePixelHeight = _maxImageHeight;
                bitmap.DecodePixelType = DecodePixelType.HighQuality;
                
                bitmap.EndInit();
                bitmap.Freeze();
                
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        public void ClearCache()
        {
            _cacheLock.Wait();
            try
            {
                _cache.Clear();
            }
            finally
            {
                _cacheLock.Release();
            }
        }
    }
}
