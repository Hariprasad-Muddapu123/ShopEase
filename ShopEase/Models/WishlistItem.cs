using System.ComponentModel.DataAnnotations;

namespace ShopEase.Models;

public class WishlistItem
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public int ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
