using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

/// <summary>
/// Lets administrators manage the product catalog and update the status of customer orders.
/// </summary>
[Authorize(Roles = "Admin")]
public class AdminController( IProductService productService, IOrderService orderService) : Controller
{
    private readonly IProductService _productService = productService;
    private readonly IOrderService _orderService = orderService;

    /// <summary>
    /// Lists active and inactive products for administrators.
    /// </summary>
    /// <returns>The admin product list.</returns>
    public async Task<IActionResult> Index()
    {
        var products = await _productService.GetAllAsync(); 
        return View(products);
    }

    /// <summary>
    /// Lists orders across all customer accounts.
    /// </summary>
    /// <returns>The admin order list.</returns>
    [HttpGet]
    public async Task<IActionResult> Orders()
    {
        var orders = await _orderService.GetAllOrdersAsync();
        return View(orders);
    }

    /// <summary>
    /// Shows an administrator the items and details of a customer order.
    /// </summary>
    /// <param name="id">The order ID.</param>
    /// <returns>The order details page, or HTTP 404 if the order is missing.</returns>
    [HttpGet]
    public async Task<IActionResult> OrderDetails(int id)
    {
        var order = await _orderService.GetOrderAsync( id, string.Empty, canViewAllOrders: true);

        if (order is null)
        {
            return NotFound();
        }

        return View(order);
    }

    /// <summary>
    /// Requests a change to a customer order's status.
    /// </summary>
    /// <param name="id">The order ID.</param>
    /// <param name="status">The requested order status.</param>
    /// <returns>A redirect to the order details with a success or error message.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrderStatus(int id, string status)
    {
        var result = await _orderService.UpdateOrderStatusAsync(id, status);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = "Order status updated successfully.";
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    /// <summary>
    /// Opens the form for a new catalog product.
    /// </summary>
    /// <returns>The product form with the active option selected.</returns>
    [HttpGet]
    public IActionResult Create()
    {
        return View(new Product
        {
            IsActive = true
        });
    }

    /// <summary>
    /// Adds a product to the catalog.
    /// </summary>
    /// <param name="product">The product details entered in the form.</param>
    /// <returns>A redirect to the admin product list, or the form again if validation fails.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Product product)
    {
        if (!ModelState.IsValid)
        {
            return View(product);
        }

        await _productService.AddAsync(product);

        TempData["SuccessMessage"] = "Product created successfully.";

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Loads a catalog product for editing.
    /// </summary>
    /// <param name="id">The product ID.</param>
    /// <returns>The product form, or HTTP 404 if the product is missing.</returns>
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var product = await _productService.GetByIdAsync(id);

        if (product is null)
        {
            return NotFound();
        }

        return View(product);
    }

    /// <summary>
    /// Saves changes to an existing catalog product.
    /// </summary>
    /// <param name="id">The product ID from the URL.</param>
    /// <param name="product">The updated product details from the form.</param>
    /// <returns>
    /// A redirect to the admin product list, or the form again if validation fails.
    /// Returns HTTP 400 for mismatched IDs or HTTP 404 for a missing product.
    /// </returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit( int id, Product product)
    {
        if (id != product.Id)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            return View(product);
        }

        var updated = await _productService.UpdateAsync(id, product);

        if (!updated)
        {
            return NotFound();
        }

        TempData["SuccessMessage"] = "Product updated successfully.";

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Removes the selected product from the catalog if it exists.
    /// </summary>
    /// <param name="id">The ID of the product to remove.</param>
    /// <returns>A redirect to the admin product list.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (await _productService.DeleteAsync(id))
        {
            TempData["SuccessMessage"] = "Product deleted successfully.";
        }

        return RedirectToAction(nameof(Index));
    }
}
