using Microsoft.Data.Sqlite;

namespace ShopEase.Data;

public sealed record RollbackSnapshots(string Mvc, string Catalog, string Ordering, string Customer);

/// <summary>
/// Builds a rollback database from an MVC snapshot and the tables owned by each service.
/// </summary>
public static class LegacyRollbackCandidate
{
    // Parent tables precede child tables so inserts and reverse-order deletes respect foreign keys.
    private static readonly OwnedTable[] Tables =
    [
        new("catalog", "Products", "Id, Name, Category, Description, Price, StockQuantity, ImageUrl, IsActive", true),
        new("catalog", "InventoryReservations", "Id, Status, CreatedAtUtc, ReleasedAtUtc", false),
        new("catalog", "InventoryReservationItems", "Id, ReservationId, ProductId, ProductName, Price, Quantity", true),
        new("catalog", "InventoryRestockOperations", "Id, CreatedAtUtc", false),
        new("ordering", "Orders",
            "Id, UserId, CustomerName, Email, Phone, Address, City, State, PostalCode, OrderDate, TotalAmount, Status, InventoryReservationId", true),
        new("ordering", "OrderItems", "Id, OrderId, ProductId, ProductName, Price, Quantity, Total", true),
        new("customer", "SavedAddresses",
            "Id, UserId, Label, RecipientName, Phone, AddressLine, City, State, PostalCode, IsDefault", true),
        new("customer", "WishlistItems", "Id, UserId, ProductId, CreatedAtUtc", true)
    ];

    public static async Task CreateAsync(RollbackSnapshots snapshots, string outputPath)
    {
        var mvcPath = RequireSnapshot(snapshots.Mvc);
        var catalogPath = RequireSnapshot(snapshots.Catalog);
        var orderingPath = RequireSnapshot(snapshots.Ordering);
        var customerPath = RequireSnapshot(snapshots.Customer);
        outputPath = Path.GetFullPath(outputPath);
        if (Path.Exists(outputPath))
        {
            throw new IOException("The output already exists. Choose a new candidate file.");
        }

        var outputDirectory = Path.GetDirectoryName(outputPath)!;
        if (!Directory.Exists(outputDirectory))
        {
            throw new DirectoryNotFoundException("The candidate's parent directory does not exist.");
        }

        var staging = Directory.CreateDirectory(Path.Combine(outputDirectory, $".shopease-rollback-{Guid.NewGuid():N}"));
        var stagedPath = Path.Combine(staging.FullName, "candidate.db");
        try
        {
            await using (var mvc = OpenConnection(mvcPath, SqliteOpenMode.ReadOnly))
            await using (var candidate = OpenConnection(stagedPath, SqliteOpenMode.ReadWriteCreate))
            {
                await mvc.OpenAsync();
                await candidate.OpenAsync();
                mvc.BackupDatabase(candidate);
                // Publish a standalone database file with no write-ahead log to carry along.
                await ExecuteAsync(candidate, null, "PRAGMA main.journal_mode = DELETE;");
                await AttachReadOnlyAsync(candidate, catalogPath, "catalog");
                await AttachReadOnlyAsync(candidate, orderingPath, "ordering");
                await AttachReadOnlyAsync(candidate, customerPath, "customer");
                await ReconcileAsync(candidate);
            }

            File.Move(stagedPath, outputPath);
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private static async Task ReconcileAsync(SqliteConnection candidate)
    {
        await using var transaction = candidate.BeginTransaction(deferred: true);
        await ValidateSnapshotsAsync(candidate, transaction);

        for (var i = Tables.Length - 1; i >= 0; i--)
        {
            await ExecuteAsync(candidate, transaction, $"DELETE FROM main.{Tables[i].Name};");
        }

        foreach (var table in Tables)
        {
            await ExecuteAsync(candidate, transaction, $"""
                INSERT INTO main.{table.Name} ({table.Columns})
                SELECT {table.Columns} FROM {table.Owner}.{table.Name};
                """);
            if (table.AutoIncrement)
            {
                await PreserveSequenceAsync(candidate, transaction, table);
            }
        }

        await RequireNoRowsAsync(candidate, transaction, "PRAGMA main.foreign_key_check;",
            "The candidate failed its foreign-key check.");
        await transaction.CommitAsync();
    }

    private static async Task ValidateSnapshotsAsync(SqliteConnection candidate, SqliteTransaction transaction)
    {
        var ownedNames = string.Join(", ", Tables.Select(table => $"'{table.Name.ToLowerInvariant()}'"));
        await RequireNoRowsAsync(candidate, transaction, $"""
            SELECT 1 FROM main.sqlite_schema AS source
            JOIN pragma_foreign_key_list(source.name, 'main') AS fk
            WHERE source.type = 'table'
                AND LOWER(source.name) NOT IN ({ownedNames}) AND LOWER(fk."table") IN ({ownedNames})
            UNION ALL
            SELECT 1 FROM main.sqlite_schema WHERE type = 'trigger' AND LOWER(tbl_name) IN ({ownedNames})
            LIMIT 1;
            """, "The MVC schema has foreign keys or triggers that could change data outside the rollback tables.");

        await RequireNoRowsAsync(candidate, transaction, """
            SELECT 1 FROM main.Orders AS mvc
            LEFT JOIN ordering.Orders AS service ON service.Id = mvc.Id
            WHERE service.Id IS NULL OR service.UserId <> mvc.UserId OR service.OrderDate <> mvc.OrderDate
            LIMIT 1;
            """, "The service snapshots omit a baseline order or an order ID has conflicting ownership.");

        await RequireNoRowsAsync(candidate, transaction, """
            SELECT 1 WHERE NOT EXISTS (SELECT 1 FROM catalog.Products)
            UNION ALL
            SELECT 1 FROM ordering.Orders AS orders
            JOIN ordering.OrderItems AS item ON item.OrderId = orders.Id
            WHERE orders.Status IN ('Placed', 'Processing')
                AND NOT EXISTS (SELECT 1 FROM catalog.Products AS product WHERE product.Id = item.ProductId)
            LIMIT 1;
            """, "The Catalog snapshot is empty or a cancellable order references a deleted product.");

        await RequireNoRowsAsync(candidate, transaction, """
            SELECT 1 FROM ordering.Orders AS orders
            LEFT JOIN catalog.InventoryReservations AS reservation ON reservation.Id = orders.InventoryReservationId
            WHERE NULLIF(TRIM(orders.InventoryReservationId), '') IS NOT NULL
                AND (reservation.Id IS NULL OR reservation.Status <>
                    CASE WHEN orders.Status = 'Cancelled' THEN 'Released' ELSE 'Reserved' END)
            UNION ALL
            SELECT 1 FROM catalog.InventoryReservations AS reservation
            WHERE reservation.Status = 'Reserved' AND NOT EXISTS (
                SELECT 1 FROM ordering.Orders AS orders WHERE orders.InventoryReservationId = reservation.Id)
            LIMIT 1;
            """, "Catalog and Ordering contain missing, inconsistent, or unclaimed inventory reservations.");

        await RequireNoRowsAsync(candidate, transaction, """
            SELECT 1 FROM ordering.Orders AS orders
            WHERE orders.UserId <> ''
                AND NOT EXISTS (SELECT 1 FROM main.Orders AS mvc WHERE mvc.Id = orders.Id)
                AND NOT EXISTS (SELECT 1 FROM main.AspNetUsers AS account WHERE account.Id = orders.UserId)
            LIMIT 1;
            """, "A new service order has no corresponding MVC account.");

        await RequireNoRowsAsync(candidate, transaction, """
            SELECT 1 FROM customer.CustomerProfiles AS profile
            LEFT JOIN main.AspNetUsers AS account ON account.Id = profile.UserId
            WHERE account.Id IS NULL OR profile.FullName <> account.FullName
                OR profile.Email <> COALESCE(account.Email, '') OR profile.Phone <> COALESCE(account.PhoneNumber, '')
            UNION ALL
            SELECT 1 FROM customer.SavedAddresses AS address
            WHERE NOT EXISTS (SELECT 1 FROM main.AspNetUsers AS account WHERE account.Id = address.UserId)
            UNION ALL
            SELECT 1 FROM customer.WishlistItems AS item
            WHERE NOT EXISTS (SELECT 1 FROM main.AspNetUsers AS account WHERE account.Id = item.UserId)
            LIMIT 1;
            """, "Customer snapshots disagree with MVC Identity or contain records without an MVC account.");
    }

    private static async Task PreserveSequenceAsync(
        SqliteConnection candidate, SqliteTransaction transaction, OwnedTable table)
    {
        await using var command = candidate.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            INSERT INTO main.sqlite_sequence (name, seq)
            SELECT name, seq FROM {table.Owner}.sqlite_sequence
            WHERE name = $name AND NOT EXISTS (SELECT 1 FROM main.sqlite_sequence WHERE name = $name);

            UPDATE main.sqlite_sequence
            SET seq = MAX(seq, COALESCE((SELECT seq FROM {table.Owner}.sqlite_sequence WHERE name = $name), 0))
            WHERE name = $name;
            """;
        command.Parameters.AddWithValue("$name", table.Name);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AttachReadOnlyAsync(SqliteConnection connection, string path, string alias)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"ATTACH DATABASE $path AS {alias};";
        command.Parameters.AddWithValue("$path", FileUri(path, "mode=ro"));
        await command.ExecuteNonQueryAsync();
    }

    private static async Task RequireNoRowsAsync(
        SqliteConnection connection, SqliteTransaction transaction, string sql, string error)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            throw new InvalidOperationException(error);
        }
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static SqliteConnection OpenConnection(string path, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder
        {
            // URI processing also needs to be enabled on the main connection for ATTACH.
            DataSource = FileUri(path), Mode = mode, Pooling = false, ForeignKeys = true
        }.ConnectionString);

    private static string FileUri(string path, string query = "") =>
        new UriBuilder(Uri.UriSchemeFile, "") { Path = path, Query = query }.Uri.AbsoluteUri;

    private static string RequireSnapshot(string path)
    {
        var fullPath = Path.GetFullPath(path);
        return File.Exists(fullPath)
            ? fullPath
            : throw new FileNotFoundException("A rollback snapshot does not exist.", fullPath);
    }

    private sealed record OwnedTable(string Owner, string Name, string Columns, bool AutoIncrement);
}
