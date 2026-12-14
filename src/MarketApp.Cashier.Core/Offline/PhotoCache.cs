using MarketApp.Cashier.Core.Sales;
using SkiaSharp;

namespace MarketApp.Cashier.Core.Offline;

/// <summary>
/// Product photos kept on this PC so the register shows them offline too (Ahmed 2026-12-14).
/// The API stores photos as WebP; Windows 10 cannot always decode WebP, so each photo is saved here as a PNG of at most
/// <see cref="MaxSide"/> pixels, named by photo id and content hash (a changed photo gets a new file).
/// Files of photos that are no longer in the catalog are removed after each download round.
/// </summary>
public sealed class PhotoCache
{
    public const int MaxSide = 480;
    private readonly string folder;
    private readonly Func<SellableProduct, CancellationToken, Task<byte[]?>> download;
    private int running;

    public PhotoCache(string dataFolder, Func<SellableProduct, CancellationToken, Task<byte[]?>> download)
    {
        folder = Path.Combine(dataFolder, "Photos");
        this.download = download;
    }

    /// <summary>Raised (on a worker thread) after new photos were saved.</summary>
    public event Action? PhotosChanged;

    private string FileFor(SellableProduct p) =>
        Path.Combine(folder, $"{p.PhotoId:N}-{Safe(p.PhotoHash)}.png");

    private static string Safe(string? hash) =>
        new string((hash ?? "").Where(char.IsAsciiLetterOrDigit).Take(16).ToArray()) is { Length: > 0 } s ? s : "0";

    /// <summary>The saved photo of a product, or null when it has none or it is not downloaded yet.</summary>
    public string? PathFor(SellableProduct? product)
    {
        if (product?.PhotoId is null) return null;
        string path = FileFor(product);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Downloads the photos that are missing (one round at a time; a second call while one runs is ignored).</summary>
    public async Task<int> SyncAsync(IReadOnlyCollection<SellableProduct> catalog, CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref running, 1) == 1) return 0;
        int saved = 0;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var product in catalog.Where(p => p.PhotoId is not null))
            {
                ct.ThrowIfCancellationRequested();
                string path = FileFor(product);
                if (File.Exists(path)) continue;
                byte[]? bytes;
                try { bytes = await download(product, ct); }
                catch (HttpRequestException) { break; }      // offline: try again at the next catalog refresh
                catch (TaskCanceledException) when (!ct.IsCancellationRequested) { break; }
                if (bytes is null || ToPng(bytes) is not { } png) continue;
                string temp = path + ".tmp";
                await File.WriteAllBytesAsync(temp, png, ct);
                File.Move(temp, path, overwrite: true);
                saved++;
            }
            Prune(catalog);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        finally { Volatile.Write(ref running, 0); }
        if (saved > 0) PhotosChanged?.Invoke();
        return saved;
    }

    private void Prune(IReadOnlyCollection<SellableProduct> catalog)
    {
        var keep = catalog.Where(p => p.PhotoId is not null).Select(p => Path.GetFileName(FileFor(p))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder))
            if (!keep.Contains(Path.GetFileName(file)))
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Decodes JPEG/PNG/WebP and re-encodes as PNG, scaled down to <see cref="MaxSide"/>. Null if the bytes are not an image.</summary>
    internal static byte[]? ToPng(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);   // null when the bytes are not an image
        if (codec is null) return null;
        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0) return null;
        double scale = Math.Min(1d, (double)MaxSide / Math.Max(decoded.Width, decoded.Height));
        var bitmap = decoded;
        SKBitmap? resized = null;
        if (scale < 1)
        {
            resized = decoded.Resize(new SKImageInfo(Math.Max(1, (int)Math.Round(decoded.Width * scale)), Math.Max(1, (int)Math.Round(decoded.Height * scale))),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            if (resized is not null) bitmap = resized;
        }
        try
        {
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return png?.ToArray();
        }
        finally { resized?.Dispose(); }
    }
}
