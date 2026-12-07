using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.CustomerService.Data;

public static class CustomerDataMigrator
{
    public static async Task CopyLegacyDataAsync(
        CustomerDbContext destination,
        string legacyConnectionString,
        ILogger logger)
    {
        if (await destination.CustomerProfiles.AnyAsync() ||
            await destination.SavedAddresses.AnyAsync() ||
            await destination.WishlistItems.AnyAsync())
        {
            logger.LogInformation("Customer database already contains data; legacy copy was skipped.");
            return;
        }

        var builder = new SqliteConnectionStringBuilder(legacyConnectionString);
        if (builder.DataSource != ":memory:" && !File.Exists(builder.DataSource))
        {
            logger.LogInformation("Legacy ShopEase database was not found; no customer data was copied.");
            return;
        }

        await using var connection = new SqliteConnection(builder.ConnectionString);
        await connection.OpenAsync();
        try
        {
            var profiles = await ReadProfilesAsync(connection);
            var addresses = await ReadAddressesAsync(connection);
            var wishlist = await ReadWishlistAsync(connection);
            await using var transaction = await destination.Database.BeginTransactionAsync();
            destination.CustomerProfiles.AddRange(profiles);
            destination.SavedAddresses.AddRange(addresses);
            destination.WishlistItems.AddRange(wishlist);
            await destination.SaveChangesAsync();
            await transaction.CommitAsync();
            logger.LogInformation(
                "Copied {ProfileCount} profiles, {AddressCount} addresses, and {WishlistCount} wishlist items into the Customer database.",
                profiles.Count,
                addresses.Count,
                wishlist.Count);
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(exception, "The legacy database does not contain the customer schema.");
        }
    }

    private static async Task<List<CustomerProfile>> ReadProfilesAsync(SqliteConnection connection)
    {
        var values = new List<CustomerProfile>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, FullName, COALESCE(Email, ''), COALESCE(PhoneNumber, '') FROM AspNetUsers";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(new CustomerProfile
            {
                UserId = reader.GetString(0),
                FullName = reader.GetString(1),
                Email = reader.GetString(2),
                Phone = reader.GetString(3)
            });
        }
        return values;
    }

    private static async Task<List<SavedAddress>> ReadAddressesAsync(SqliteConnection connection)
    {
        var values = new List<SavedAddress>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, UserId, Label, RecipientName, Phone, AddressLine, City, State, PostalCode, IsDefault FROM SavedAddresses";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(new SavedAddress
            {
                Id = reader.GetInt32(0), UserId = reader.GetString(1), Label = reader.GetString(2),
                RecipientName = reader.GetString(3), Phone = reader.GetString(4), AddressLine = reader.GetString(5),
                City = reader.GetString(6), State = reader.GetString(7), PostalCode = reader.GetString(8),
                IsDefault = reader.GetBoolean(9)
            });
        }
        return values;
    }

    private static async Task<List<WishlistItem>> ReadWishlistAsync(SqliteConnection connection)
    {
        var values = new List<WishlistItem>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, UserId, ProductId, CreatedAtUtc FROM WishlistItems";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(new WishlistItem
            {
                Id = reader.GetInt32(0), UserId = reader.GetString(1), ProductId = reader.GetInt32(2),
                CreatedAtUtc = reader.GetDateTime(3)
            });
        }
        return values;
    }
}
