namespace MarketApp.Application.Common.Exceptions;
public sealed class PriceFloorException(Guid branchId,Guid productId,string message="السعر أقل من الحد الآمن للبيع. رُفض التعديل؛ راجع المالك أو مسؤول المالية.") : Exception(message)
{
    public Guid BranchId { get; } = branchId;
    public Guid ProductId { get; } = productId;
}
