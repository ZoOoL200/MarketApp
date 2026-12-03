using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MarketApp.Cashier;

internal sealed class RegisterServer
{
    private const string LocalAddress = "https://localhost:7126/";
    private static readonly string DeviceDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketApp", "Cashier");
    private static readonly string SettingsPath = Path.Combine(DeviceDirectory, "server-url.txt");
    internal static readonly RegisterServer Local = new(new Uri(LocalAddress));

    internal RegisterServer(Uri address, string? salesDirectory = null)
    {
        Address = address;
        // Cashier 01–04 stored both kinds of pending invoices at the root for this exact local API.
        SalesDirectory = salesDirectory ?? (address.AbsoluteUri == LocalAddress ? DeviceDirectory :
            Path.Combine(DeviceDirectory, "Servers", Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri)))));
        Outbox = new OfflineRegister(SalesDirectory);
    }

    internal Uri Address { get; }
    internal string SalesDirectory { get; }
    internal OfflineRegister Outbox { get; }

    internal static RegisterServer Parse(string value)
    {
        value = value.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(address.Host) ||
            !string.IsNullOrEmpty(address.UserInfo) || value.Any(char.IsWhiteSpace) ||
            value.IndexOfAny(['?', '#', '\\']) >= 0)
            throw new FormatException("أدخل عنوان HTTPS للخادم دون بيانات دخول أو معاملات بحث.");
        return new RegisterServer(new Uri(address.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/"));
    }

    internal static RegisterServer Load()
    {
        try { return Parse(File.ReadAllText(SettingsPath)); }
        catch (FileNotFoundException) { return Local; }
        catch (DirectoryNotFoundException) { return Local; }
    }

    internal void Save()
    {
        Directory.CreateDirectory(DeviceDirectory);
        string temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, Address.AbsoluteUri);
        File.Move(temp, SettingsPath, overwrite: true);
    }
}
