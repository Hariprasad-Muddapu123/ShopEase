using System.ComponentModel.DataAnnotations;

namespace ShopEase.ViewModels;

public class SavedAddressViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Address label is required.")]
    [StringLength(50)]
    [Display(Name = "Address label")]
    public string Label { get; set; } = string.Empty;

    [Required(ErrorMessage = "Recipient name is required.")]
    [StringLength(100)]
    [Display(Name = "Recipient name")]
    public string RecipientName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required.")]
    [Phone(ErrorMessage = "Enter a valid phone number.")]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Address is required.")]
    [StringLength(300)]
    [Display(Name = "Address")]
    public string AddressLine { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string City { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string State { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    [Display(Name = "Postal code")]
    public string PostalCode { get; set; } = string.Empty;

    [Display(Name = "Make this my default address")]
    public bool IsDefault { get; set; }
}
