using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(
        ApplicationDbContext context,
        RoleManager<IdentityRole> roleManager)
    {
        await context.Database.MigrateAsync();

        string[] roles = ["Admin", "Customer"];

        foreach (var roleName in roles)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(
                    new IdentityRole(roleName));
            }
        }

        if (context.Products.Any())
        {
            return;
        }

        var products = new List<Product>
        {
            new()
            {
                Name = "Wireless Headphones",
                Category = "Electronics",
                Description = "Bluetooth wireless headphones with noise cancellation.",
                Price = 2999,
                StockQuantity = 25,
                ImageUrl = "https://placehold.co/600x400/212529/FFFFFF?text=Headphones",
                IsActive = true
            },
            new()
            {
                Name = "Smart Watch",
                Category = "Electronics",
                Description = "Fitness tracking smart watch with heart-rate monitoring.",
                Price = 4499,
                StockQuantity = 15,
                ImageUrl = "https://placehold.co/600x400/0d6efd/FFFFFF?text=Smart+Watch",
                IsActive = true
            },
            new()
            {
                Name = "Laptop Backpack",
                Category = "Accessories",
                Description = "Water-resistant backpack with a padded laptop compartment.",
                Price = 1499,
                StockQuantity = 30,
                ImageUrl = "https://placehold.co/600x400/198754/FFFFFF?text=Backpack",
                IsActive = true
            },
            new()
            {
                Name = "Running Shoes",
                Category = "Footwear",
                Description = "Lightweight running shoes designed for everyday comfort.",
                Price = 2499,
                StockQuantity = 20,
                ImageUrl = "https://placehold.co/600x400/dc3545/FFFFFF?text=Running+Shoes",
                IsActive = true
            },
            new()
            {
                Name = "Cotton T-Shirt",
                Category = "Clothing",
                Description = "Comfortable premium cotton round-neck T-shirt.",
                Price = 799,
                StockQuantity = 50,
                ImageUrl = "https://placehold.co/600x400/6f42c1/FFFFFF?text=T-Shirt",
                IsActive = true
            },
            new()
            {
                Name = "Coffee Maker",
                Category = "Home Appliances",
                Description = "Compact coffee maker suitable for home and office.",
                Price = 3499,
                StockQuantity = 12,
                ImageUrl = "https://placehold.co/600x400/fd7e14/FFFFFF?text=Coffee+Maker",
                IsActive = true
            }
        };

        context.Products.AddRange(products);
        await context.SaveChangesAsync();
    }
}