using MarketApp.Cashier.Core.Offline;
using MarketApp.Cashier.Core.Sales;
using SkiaSharp;

namespace MarketApp.Cashier.Core.Tests;

/// <summary>Barcode codes typed on the Arabic keyboard layout, and product photos kept on the register PC.</summary>
public sealed class ScanAndPhotoTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "cashier-photos-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private static SellableProduct Product(string sku, Guid? photo = null, string? hash = null) =>
        new(Guid.NewGuid(), "صنف " + sku, sku, 1000, 1, 5, PhotoId: photo, PhotoHash: hash);

    [Theory]
    [InlineData("CH-USB-2P", "CH-USB-2P")]          // English layout: unchanged
    [InlineData("}أ-ـ٫{-2؛", "CH-J٫V-2P")]          // Shift layer: C=} H=أ J=ـ V={ P=؛ (٫ is not a key, kept)
    [InlineData("ؤا-عسب-2ح", "ch-usf-2p")]          // lower case keys
    [InlineData("لآلا", "Bb")]                       // two-character keys
    [InlineData("١٢٣", "123")]                       // Arabic-Indic digits
    public void Arabic_layout_text_maps_back_to_the_keys(string typed, string latin) =>
        Assert.Equal(latin, ScanCode.ToLatinKeys(typed));

    [Fact]
    public void A_sku_scanned_on_the_Arabic_layout_is_still_found()
    {
        var charger = Product("CH-USB-2P");
        var catalog = new[] { Product("WP-01"), charger };
        // What a scanner types for "CH-USB-2P" when Windows is on Arabic (101): Shift+C, Shift+H, -, Shift+U, Shift+S, Shift+B, -, 2, Shift+P
        Assert.Same(charger, ScanCode.Find(catalog, "}أ-‘ٍلآ-2؛"));
        Assert.Same(charger, ScanCode.Find(catalog, "ch-usb-2p"));
        Assert.Null(ScanCode.Find(catalog, "ZZ-404"));
        Assert.Null(ScanCode.Find(catalog, "CH-USB"));   // a partial code never matches a SKU
    }

    [Fact]
    public void Display_photo_is_the_first_one_from_the_catalog()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var dto = new Application.DTOs.Sales.CatalogProductDto(Guid.NewGuid(), "شاحن", "CH-1", 3000, 1,
            [new(first, "k1", "image/webp", 10, "hash1", 0, DateTime.UtcNow), new(second, "k2", "image/webp", 10, "hash2", 1, DateTime.UtcNow)]);
        var product = SellableProduct.From(dto, 4);
        Assert.Equal(first, product.PhotoId);
        Assert.Equal("hash1", product.PhotoHash);
        Assert.Null(SellableProduct.From(dto with { Photos = [] }, 4).PhotoId);
    }

    private static byte[] Image(SKEncodedImageFormat format, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.OrangeRed);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 80);
        return data.ToArray();
    }

    [Fact]
    public async Task Photos_are_saved_as_small_png_and_kept_for_offline()
    {
        var withPhoto = Product("CH-1", Guid.NewGuid(), "abc123");
        var noPhoto = Product("WP-1");
        int downloads = 0;
        var cache = new PhotoCache(root, (_, _) => { downloads++; return Task.FromResult<byte[]?>(Image(SKEncodedImageFormat.Webp, 1200, 600)); });
        bool changed = false;
        cache.PhotosChanged += () => changed = true;

        Assert.Null(cache.PathFor(withPhoto));
        Assert.Equal(1, await cache.SyncAsync([withPhoto, noPhoto]));
        Assert.True(changed);
        string? path = cache.PathFor(withPhoto);
        Assert.NotNull(path);
        Assert.Null(cache.PathFor(noPhoto));
        using (var saved = SKBitmap.Decode(path))
        {
            Assert.Equal(PhotoCache.MaxSide, saved.Width);   // 1200×600 WebP → 480×240 PNG
            Assert.Equal(240, saved.Height);
        }
        Assert.Equal(SKEncodedImageFormat.Png, SKCodec.Create(path)!.EncodedFormat);

        // Next refresh: nothing to download again (works offline from the saved file).
        Assert.Equal(0, await cache.SyncAsync([withPhoto, noPhoto]));
        Assert.Equal(1, downloads);
    }

    [Fact]
    public async Task A_changed_or_removed_photo_replaces_the_old_file()
    {
        var photo = Guid.NewGuid();
        var v1 = Product("CH-1", photo, "v1");
        var cache = new PhotoCache(root, (_, _) => Task.FromResult<byte[]?>(Image(SKEncodedImageFormat.Jpeg, 100, 100)));
        await cache.SyncAsync([v1]);
        string old = cache.PathFor(v1)!;

        var v2 = v1 with { PhotoHash = "v2" };
        await cache.SyncAsync([v2]);
        Assert.NotNull(cache.PathFor(v2));
        Assert.False(File.Exists(old));

        await cache.SyncAsync([v2 with { PhotoId = null, PhotoHash = null }]);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(root, "Photos")));
    }

    [Fact]
    public async Task Offline_or_bad_bytes_leave_the_placeholder()
    {
        var product = Product("CH-1", Guid.NewGuid(), "h");
        var offline = new PhotoCache(root, (_, _) => throw new HttpRequestException("network down"));
        Assert.Equal(0, await offline.SyncAsync([product]));
        Assert.Null(offline.PathFor(product));

        var broken = new PhotoCache(root, (_, _) => Task.FromResult<byte[]?>([1, 2, 3, 4]));
        Assert.Equal(0, await broken.SyncAsync([product]));
        Assert.Null(broken.PathFor(product));
    }
}
