using MarketApp.Cashier.Core.Printing;
using ZXing;
using ZXing.Common;

namespace MarketApp.Cashier.Core.Tests;

/// <summary>
/// SKU labels must be readable by an independent decoder (ZXing), on screen and on paper.
/// Phone apps could not read the old preview: its modules were about 1.6 screen pixels, so rounding made
/// 1- and 2-module bars the same width. Bars are now whole dots wide.
/// </summary>
public sealed class BarcodeLabelTests
{
    private static Result? Decode(bool[] row, int height = 60, int blur = 0)
    {
        int width = row.Length;
        var pixels = new byte[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (blur == 0) { pixels[y * width + x] = row[x] ? (byte)0 : (byte)255; continue; }
                int lo = Math.Max(0, x - blur), hi = Math.Min(width - 1, x + blur), dark = 0;
                for (int i = lo; i <= hi; i++) if (row[i]) dark++;
                pixels[y * width + x] = (byte)(255 - 255 * dark / (hi - lo + 1));
            }
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = false,
            Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.CODE_128], TryHarder = true },
        };
        return reader.Decode(new RGBLuminanceSource(pixels, width, height, RGBLuminanceSource.BitmapFormat.Gray8));
    }

    [Theory]
    [InlineData("UAT-P5", 1)]
    [InlineData("UAT-P5", 2)]
    [InlineData("UAT-P5", 3)]
    [InlineData("CH-USB-2P", 2)]
    [InlineData("OIL-5W30-4L", 3)]
    [InlineData("12345678", 2)]
    [InlineData("ab c~{}", 2)]
    public void Generated_code_decodes_to_the_sku(string sku, int dotsPerModule)
    {
        var result = Decode(Code128.Row(sku, dotsPerModule));
        Assert.NotNull(result);
        Assert.Equal(BarcodeFormat.CODE_128, result.BarcodeFormat);
        Assert.Equal(sku, result.Text);
    }

    [Fact]
    public void Slightly_blurred_code_still_decodes()
    {
        // Like a phone photo of the screen: 3 pixels per module, each edge smeared over 3 pixels.
        Assert.Equal("UAT-P5", Decode(Code128.Row("UAT-P5", 3), blur: 1)?.Text);
    }

    [Fact]
    public void Quiet_zone_is_at_least_ten_modules_each_side()
    {
        var row = Code128.Row("UAT-P5", 1);
        Assert.True(Code128.QuietModules >= 10);
        Assert.All(row.Take(Code128.QuietModules), black => Assert.False(black));
        Assert.All(row.TakeLast(Code128.QuietModules), black => Assert.False(black));
        Assert.True(row[Code128.QuietModules]);
    }

    [Fact]
    public void Symbols_are_start_b_data_checksum_stop()
    {
        // U=53 A=33 T=52 -=13 P=48 5=21; (104 + 53 + 66 + 156 + 52 + 240 + 126) % 103 = 76
        Assert.Equal([104, 53, 33, 52, 13, 48, 21, 76, 106], Code128.Symbols("UAT-P5"));
        Assert.Equal(11 * 8 + 13 + 2 * Code128.QuietModules, Code128.TotalModules("UAT-P5"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("مفتاح")]
    [InlineData("A\tB")]
    public void Sku_outside_code128_b_is_refused(string sku)
    {
        Assert.False(Code128.CanEncode(sku));
        Assert.Throws<ArgumentException>(() => Code128.Symbols(sku));
    }

    [Theory]
    [InlineData(96, 3)]    // screen preview 100%
    [InlineData(120, 3)]   // screen preview 125%
    [InlineData(144, 3)]   // screen preview 150%
    [InlineData(203, 1.44)] // thermal label printer
    [InlineData(300, 1.44)]
    [InlineData(600, 1.44)] // office printer, Microsoft Print to PDF
    public void Module_is_a_whole_number_of_device_dots(double dpi, double maxModule)
    {
        double? module = Code128.ModuleDip("UAT-P5", dpi, availableDip: 360, maxModule, Math.Min(Code128.MinModuleDip, 96 / dpi));
        Assert.NotNull(module);
        double dots = module.Value * dpi / 96;
        Assert.Equal(Math.Round(dots), dots, 6);
        Assert.InRange(module.Value, 0, maxModule);
        Assert.True(dots >= 1);
    }

    [Fact]
    public void Too_narrow_label_is_refused_instead_of_printing_thin_bars()
    {
        Assert.Null(Code128.ModuleDip("OIL-5W30-4L", 203, availableDip: 60));
        Assert.NotNull(Code128.ModuleDip("OIL-5W30-4L", 203, availableDip: 200));
    }
}
