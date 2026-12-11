using System.Security.Cryptography;
using System.Text;

namespace MarketApp.Cashier.Core.Device;

/// <summary>Per-PC settings and data folder. Paths match the old WPF cashier so its saved server and queued sales carry over.</summary>
public sealed class DeviceStore
{
    public const string LocalAddress = "https://localhost:7126/";
    public static readonly string DefaultRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketApp", "Cashier");

    public DeviceStore(string? root = null) => Root = root ?? DefaultRoot;

    public string Root { get; }
    private string ServerPath => Path.Combine(Root, "server-url.txt");
    private string RegisterIdPath => Path.Combine(Root, "register-id.txt");

    /// <summary>Sales and heartbeat data are kept apart per server address.</summary>
    public string DataFolder(Uri server) => server.AbsoluteUri == LocalAddress ? Root :
        Path.Combine(Root, "Servers", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(server.AbsoluteUri))));

    public static Uri ParseServer(string value)
    {
        value = value.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(address.Host) ||
            !string.IsNullOrEmpty(address.UserInfo) || value.Any(char.IsWhiteSpace) ||
            value.IndexOfAny(['?', '#', '\\']) >= 0)
            throw new FormatException("أدخل عنوان HTTPS للخادم دون بيانات دخول أو معاملات بحث.");
        return new Uri(address.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }

    public Uri LoadServer()
    {
        try { return ParseServer(File.ReadAllText(ServerPath)); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or FormatException) { return new Uri(LocalAddress); }
    }

    public void SaveServer(Uri server) => WriteAtomic(ServerPath, server.AbsoluteUri);

    /// <summary>A stable id for this PC's register, sent with every heartbeat.</summary>
    public Guid RegisterId()
    {
        try { if (Guid.TryParse(File.ReadAllText(RegisterIdPath), out var id) && id != Guid.Empty) return id; }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        var created = Guid.NewGuid();
        WriteAtomic(RegisterIdPath, created.ToString());
        return created;
    }

    private static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
