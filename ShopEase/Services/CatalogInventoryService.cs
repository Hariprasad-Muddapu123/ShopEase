using System.Net;
using System.Net.Http.Json;
using ShopEase.Contracts.Inventory;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public sealed class CatalogInventoryService(HttpClient httpClient) : IInventoryService
{
    private readonly HttpClient _httpClient = httpClient;

    public async Task<InventoryReservationResult> ReserveAsync(
        string reservationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        var request = new InventoryReservationRequest(reservationId, items.ToArray());
        using var budget = new CancellationTokenSource(_httpClient.Timeout);
        using var firstAttempt = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
        if (_httpClient.Timeout != Timeout.InfiniteTimeSpan)
        {
            firstAttempt.CancelAfter(_httpClient.Timeout / 2);
        }

        try
        {
            return await SendReservationAsync(request, firstAttempt.Token);
        }
        catch (Exception exception) when (!budget.IsCancellationRequested && CanRetryReservation(exception))
        {
            // Catalog may already have committed this reservation.
            return await SendReservationAsync(request, budget.Token);
        }
    }

    private async Task<InventoryReservationResult> SendReservationAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            "api/inventory/reservations",
            request,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<InventoryReservationResult>(cancellationToken)
            ?? InventoryReservationResult.Failure(
                "The Catalog service returned an invalid inventory response.");
    }

    private static bool CanRetryReservation(Exception exception) =>
        exception is OperationCanceledException ||
        exception is HttpRequestException
        {
            StatusCode: null or HttpStatusCode.RequestTimeout or HttpStatusCode.InternalServerError
                or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout
        };

    public async Task<bool> ReleaseAsync(string reservationId)
    {
        using var response = await _httpClient.DeleteAsync(
            $"api/inventory/reservations/{Uri.EscapeDataString(reservationId)}");

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> ReinstateAsync(string reservationId)
    {
        using var response = await _httpClient.PostAsync(
            $"api/inventory/reservations/{Uri.EscapeDataString(reservationId)}/reinstate",
            content: null);

        if (response.StatusCode == HttpStatusCode.NotFound ||
            response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> RestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            "api/inventory/restocks",
            new InventoryRestockRequest(operationId, items));

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> UndoRestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            $"api/inventory/restocks/{Uri.EscapeDataString(operationId)}/undo",
            new InventoryRestockRequest(operationId, items));

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }
}
