using System.ComponentModel.DataAnnotations;

namespace ShopEase.Models;

public class InventoryRestockOperation
{
    [Key]
    [StringLength(100)]
    public string Id { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
}
