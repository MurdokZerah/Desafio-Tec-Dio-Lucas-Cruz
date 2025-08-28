namespace BuildingBlocks.Contracts;

public record OrderRequested(Guid OrderId, string CustomerId, DateTime OccurredAt, IReadOnlyList<Item> Items);
public record StockReserved(Guid OrderId, DateTime OccurredAt);
public record StockRejected(Guid OrderId, DateTime OccurredAt, string Reason);
public record OrderCompleted(Guid OrderId, DateTime OccurredAt);
public record Item(string Sku, int Quantity);
