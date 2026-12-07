using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.Data;

public static class DbInitializer
{
    private static readonly IReadOnlyDictionary<string, string> ProductImages =
        new Dictionary<string, string>
        {
            ["Wireless Headphones"] = "/images/products/wireless-headphones.png",
            ["Smart Watch"] = "/images/products/smart-watch.png",
            ["Laptop Backpack"] = "/images/products/laptop-backpack-v2.png",
            ["Running Shoes"] = "/images/products/running-shoes.png",
            ["Cotton T-Shirt"] = "/images/products/cotton-tshirt-v2.png",
            ["Coffee Maker"] = "/images/products/coffee-maker.png"
        };

    public static async Task SeedAsync(
        ApplicationDbContext context,
        RoleManager<IdentityRole> roleManager,
        bool seedProducts = true)
    {
        string[] roles = ["Admin", "Customer"];

        foreach (var roleName in roles)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        if (seedProducts)
        {
            await SeedProductsAsync(context);
        }
    }

    public static async Task SeedProductsAsync(ICatalogDataContext context)
    {
        var seededProductNames = ProductImages.Keys.ToList();
        var placeholderProducts = await context.Products
            .Where(product => seededProductNames.Contains(product.Name) &&
                              (product.ImageUrl.Contains("placehold.co") ||
                               (product.Name == "Laptop Backpack" &&
                                product.ImageUrl == "/images/products/laptop-backpack.png") ||
                               (product.Name == "Cotton T-Shirt" &&
                                product.ImageUrl == "/images/products/cotton-tshirt.png")))
            .ToListAsync();

        foreach (var product in placeholderProducts)
        {
            product.ImageUrl = ProductImages[product.Name];
        }

        if (placeholderProducts.Count > 0)
        {
            await context.SaveChangesAsync();
        }

        if (await context.Products.AnyAsync())
        {
            return;
        }

        var products = new List<Product>
        {
            new()
            {
                Name = "Wireless Headphones", Category = "Electronics",
                Description = "Bluetooth wireless headphones with noise cancellation.",
                Price = 2999, StockQuantity = 25,
                ImageUrl = ProductImages["Wireless Headphones"], IsActive = true
            },
            new()
            {
                Name = "Smart Watch", Category = "Electronics",
                Description = "Fitness tracking smart watch with heart-rate monitoring.",
                Price = 4499, StockQuantity = 15,
                ImageUrl = ProductImages["Smart Watch"], IsActive = true
            },
            new()
            {
                Name = "Laptop Backpack", Category = "Accessories",
                Description = "Water-resistant backpack with a padded laptop compartment.",
                Price = 1499, StockQuantity = 30,
                ImageUrl = ProductImages["Laptop Backpack"], IsActive = true
            },
            new()
            {
                Name = "Running Shoes", Category = "Footwear",
                Description = "Lightweight running shoes designed for everyday comfort.",
                Price = 2499, StockQuantity = 20,
                ImageUrl = ProductImages["Running Shoes"], IsActive = true
            },
            new()
            {
                Name = "Cotton T-Shirt", Category = "Clothing",
                Description = "Comfortable premium cotton round-neck T-shirt.",
                Price = 799, StockQuantity = 50,
                ImageUrl = ProductImages["Cotton T-Shirt"], IsActive = true
            },
            new()
            {
                Name = "Coffee Maker", Category = "Home Appliances",
                Description = "Compact coffee maker suitable for home and office.",
                Price = 3499, StockQuantity = 12,
                ImageUrl = ProductImages["Coffee Maker"], IsActive = true
            }
        };

        context.Products.AddRange(products);
        await context.SaveChangesAsync();
    }
}
