using System.ComponentModel.DataAnnotations;

namespace ShopEase.CustomerService.Data;

public sealed class CustomerProfile
{
    [Key]
    public string UserId { get; set; } = string.Empty;

    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Phone { get; set; } = string.Empty;
}
