using System.Net;

namespace RouteMap.Core;

public readonly record struct TileKey(int Zoom, int X, int Y);

public interface ITileSource
{
    // Получает содержимое картинки по её масштабу и индексам.
    Task<byte[]> GetTileAsync(TileKey tile, CancellationToken cancellationToken = default);
}

/// <summary>Только видимые тайлы; постоянный User-Agent и локальный кэш минимум на 7 дней.</summary>
public sealed class OpenStreetMapTileSource : ITileSource, IDisposable
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly SemaphoreSlim _connections = new(4);
    private readonly string _cacheDirectory;

    // Запоминает папку кэша и задаёт идентификатор HTTP-клиента.
    public OpenStreetMapTileSource(string cacheDirectory)
    {
        _cacheDirectory = cacheDirectory;
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("RouteMapStudent/1.0 (Avalonia desktop educational map viewer)");
    }

    // Берёт тайл с диска или скачивает его с OpenStreetMap и кэширует.
    public async Task<byte[]> GetTileAsync(TileKey tile, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(_cacheDirectory, tile.Zoom.ToString(), tile.X.ToString(), $"{tile.Y}.png");
        var exists = File.Exists(path);
        if (exists && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(7))
            return await File.ReadAllBytesAsync(path, cancellationToken);

        await _connections.WaitAsync(cancellationToken);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://tile.openstreetmap.org/{tile.Zoom}/{tile.X}/{tile.Y}.png");
            if (exists) request.Headers.IfModifiedSince = File.GetLastWriteTimeUtc(path);
            using var response = await _client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotModified && exists)
            {
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                return await File.ReadAllBytesAsync(path, cancellationToken);
            }
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, data, cancellationToken);
            return data;
        }
        catch (Exception ex) when (exists && ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        finally { _connections.Release(); }
    }

    // Освобождает HTTP-клиент.
    public void Dispose() => _client.Dispose();
}
