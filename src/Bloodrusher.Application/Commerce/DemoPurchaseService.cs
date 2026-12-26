namespace Bloodrusher.Application.Commerce;

public interface IDemoPurchaseService
{
    DemoPurchase? CreateForPaidOrder(DemoOrder order, IReadOnlyList<DemoPurchase> existingPurchases, DateTimeOffset purchasedAt);
}

/// <summary>Records a local entitlement once; this service does not grant anything in Minecraft.</summary>
public sealed class DemoPurchaseService : IDemoPurchaseService
{
    public DemoPurchase? CreateForPaidOrder(DemoOrder order, IReadOnlyList<DemoPurchase> existingPurchases, DateTimeOffset purchasedAt)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(existingPurchases);
        if (order.Status != DemoOrderStatus.Paid || existingPurchases.Any(x => x.OrderId == order.Id))
            return null;
        return new DemoPurchase("purchase:" + order.Id, order.Id, order.ProductId, order.ProductName,
            order.ProductCategory, order.ImageKey, order.AmountMinorUnits, order.CurrencyCode,
            purchasedAt, "Приобретено (демо)");
    }
}
