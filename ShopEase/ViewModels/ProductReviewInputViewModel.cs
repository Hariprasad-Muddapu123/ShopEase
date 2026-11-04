using System.ComponentModel.DataAnnotations;

namespace ShopEase.ViewModels;

public class ProductReviewInputViewModel
{
    [Range(1, 5, ErrorMessage = "Choose a rating between 1 and 5.")]
    public int Rating { get; set; }

    [Required(ErrorMessage = "A review comment is required.")]
    [StringLength(1000, ErrorMessage = "Your review cannot exceed 1000 characters.")]
    public string Comment { get; set; } = string.Empty;
}
