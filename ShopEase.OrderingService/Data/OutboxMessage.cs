using System.ComponentModel.DataAnnotations;

namespace ShopEase.OrderingService.Data;

public sealed class OutboxMessage
{
    public long Id { get; set; }

    [MaxLength(100)]
    public string Type { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public DateTime OccurredAtUtc { get; set; }

    public DateTime? ProcessedAtUtc { get; set; }
}
