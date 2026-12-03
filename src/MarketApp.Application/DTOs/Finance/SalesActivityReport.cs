namespace MarketApp.Application.DTOs.Finance;

public sealed record SalesDay(DateOnly Day, int SalesCount, decimal GrossSdg, int ReturnsCount, decimal RefundsSdg)
{
    public decimal NetSdg => GrossSdg - RefundsSdg;
}
public sealed record SalesActivityReport(string BranchName, DateOnly From, DateOnly Through, IReadOnlyList<SalesDay> Days)
{
    public int SalesCount => Days.Sum(d => d.SalesCount);
    public int ReturnsCount => Days.Sum(d => d.ReturnsCount);
    public decimal GrossSdg => Days.Sum(d => d.GrossSdg);
    public decimal RefundsSdg => Days.Sum(d => d.RefundsSdg);
    public decimal NetSdg => GrossSdg - RefundsSdg;
}
