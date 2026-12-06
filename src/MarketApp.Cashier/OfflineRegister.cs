using System.IO;
using System.Text.Json;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier;

internal sealed record QueuedSale(Guid BranchId, Guid SellerId, SyncSaleDto Submission, CashReceipt Receipt)
{
    public Guid Id => Submission.Sale.ClientSaleId;
}

internal sealed class OfflineRegister(string salesDirectory)
{
    private string DirectoryFor(Guid branch) => Path.Combine(
        salesDirectory, "Outbox", branch.ToString("N"));

    private string FileFor(QueuedSale sale) =>
        Path.Combine(DirectoryFor(sale.BranchId), sale.Id.ToString("N") + ".json");

    public List<QueuedSale> Read(Guid branch)
    {
        string directory = DirectoryFor(branch);
        if (!Directory.Exists(directory)) return [];
        var entries = new List<QueuedSale>();
        foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
        {
            var entry = JsonSerializer.Deserialize<QueuedSale>(File.ReadAllBytes(file));
            if (entry == null || entry.BranchId != branch || entry.SellerId == Guid.Empty ||
                entry.Id.ToString("N") != Path.GetFileNameWithoutExtension(file))
                throw new InvalidDataException("تعذرت قراءة فاتورة محفوظة محليًا. احتفظ بملفات المزامنة.");
            entries.Add(entry);
        }
        return entries.OrderBy(q => q.Submission.SoldAtUtc).ThenBy(q => q.Id).ToList();
    }

    public void Save(QueuedSale sale)
    {
        Directory.CreateDirectory(DirectoryFor(sale.BranchId));
        string path = FileFor(sale);
        string temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, sale);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path);
    }

    public void Acknowledge(QueuedSale sale) => File.Delete(FileFor(sale));
}
