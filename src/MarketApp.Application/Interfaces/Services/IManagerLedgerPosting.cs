namespace MarketApp.Application.Interfaces.Services;

// Posts a deduction to the branch manager's balance (BR-PRF-04) inside the caller's
// transaction. The caller saves and commits.
public interface IManagerLedgerPosting
{
    Task<Guid> DeductAsync(Guid branchId, Guid managerUserId, string kind, decimal amountSdg, Guid operationId,
        Guid actorId, string reason, string? reference, CancellationToken ct);
    Task<decimal> AvailableAsync(Guid branchId, CancellationToken ct);
}
