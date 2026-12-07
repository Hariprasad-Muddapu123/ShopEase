using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ShopEase.Models;

public class InventoryReservationItem
{
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    public string ReservationId { get; set; } = string.Empty;

    public InventoryReservation Reservation { get; set; } = null!;

    public int ProductId { get; set; }

    [Required]
    [StringLength(100)]
    public string ProductName { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    public int Quantity { get; set; }
}
