namespace MarketApp.Domain.Enums;

public enum DailyClosingStatus
{
    // The branch manager counted the drawer and sent the day's money.
    Submitted = 1,
    // BR-CLS-06: the owner confirmed receipt; the closing can no longer change.
    Confirmed = 2,
    // The owner sent it back with a reason; its records are open again for a new count.
    Returned = 3
}
