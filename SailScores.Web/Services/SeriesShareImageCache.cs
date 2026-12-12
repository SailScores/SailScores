using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace SailScores.Web.Services;

// Its own size-limited cache: the app's shared memory cache has no limit, and images are large.
public sealed class SeriesShareImageCache : IDisposable
{
    private const long MaxBytes = 128 * 1024 * 1024;
    private const int VersionEntrySize = 256;
    private static readonly TimeSpan ImageLifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan VersionLifetime = TimeSpan.FromSeconds(60);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxBytes });
    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]>>> _rendering = new();

    // A series' image version at last check. Version is null if there was no image.
    public record CheckedVersion(string Version);

    public CheckedVersion GetCheckedVersion(string seriesKey) =>
        _cache.TryGetValue(VersionKey(seriesKey), out CheckedVersion version) ? version : null;

    public void SetCheckedVersion(string seriesKey, string version)
    {
        _cache.Set(
            VersionKey(seriesKey),
            new CheckedVersion(version),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = VersionLifetime,
                Size = VersionEntrySize
            });
    }

    // Old preview URLs keep getting requested, so remember the versions found to be out of date.
    public bool IsKnownOutOfDate(string seriesKey, string version) =>
        _cache.TryGetValue(OutOfDateKey(seriesKey, version), out _);

    public void SetOutOfDate(string seriesKey, string version)
    {
        _cache.Set(
            OutOfDateKey(seriesKey, version),
            true,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = VersionLifetime,
                Size = VersionEntrySize
            });
    }

    public byte[] GetImage(string imageKey) =>
        _cache.TryGetValue(imageKey, out byte[] image) ? image : null;

    // Requests that arrive during a render wait for it, so each image is drawn once.
    public async Task<byte[]> GetOrRenderImageAsync(string imageKey, Func<Task<byte[]>> render)
    {
        var cached = GetImage(imageKey);
        if (cached != null)
        {
            return cached;
        }

        var rendering = _rendering.GetOrAdd(
            imageKey,
            _ => new Lazy<Task<byte[]>>(render));
        try
        {
            var image = await rendering.Value.ConfigureAwait(false);
            _cache.Set(
                imageKey,
                image,
                new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = ImageLifetime,
                    Size = image.Length
                });
            return image;
        }
        finally
        {
            _rendering.TryRemove(imageKey, out _);
        }
    }

    private static string VersionKey(string seriesKey) => $"version:{seriesKey}";

    private static string OutOfDateKey(string seriesKey, string version) => $"outofdate:{seriesKey}:{version}";

    public void Dispose() => _cache.Dispose();
}
