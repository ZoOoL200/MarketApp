namespace MarketApp.Application.Common.Exceptions;
public sealed class PriceFloorException(Guid branchId,Guid productId) : Exception("السعر أقل من الحد الآمن للبيع. رُفض التعديل؛ راجع المالك أو مسؤول المالية.")
{
    public Guid BranchId { get; } = branchId;
    public Guid ProductId { get; } = productId;
}
