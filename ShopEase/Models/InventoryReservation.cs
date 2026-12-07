using System.ComponentModel.DataAnnotations;

namespace ShopEase.Models;

public class InventoryReservation
{
    [Key]
    [StringLength(100)]
    public string Id { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string Status { get; set; } = InventoryReservationStatuses.Reserved;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? ReleasedAtUtc { get; set; }

    public List<InventoryReservationItem> Items { get; set; } = [];
}

public static class InventoryReservationStatuses
{
    public const string Reserved = "Reserved";
    public const string Released = "Released";
}
