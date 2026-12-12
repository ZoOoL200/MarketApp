namespace MarketApp.Domain.Entity.Main;

// Last number handed out for one document prefix (type, branch code if any, Sudan business day),
// e.g. "TR-KRT-20261212". The counter only moves forward, so a number is never reused, even when its
// document is cancelled. It is advanced inside the transaction that saves the document.
public class DocumentSequence
{
    public string Prefix { get; set; } = string.Empty;
    public long LastValue { get; set; }
}
