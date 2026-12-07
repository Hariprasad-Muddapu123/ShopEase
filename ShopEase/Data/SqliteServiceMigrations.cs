using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace ShopEase.Data;

/// <summary>
/// Lets an existing service database adopt EF migrations if its schema matches the first migration.
/// </summary>
public static class SqliteServiceMigrations
{
    public static async Task ApplyAsync(DbContext context)
    {
        var database = context.Database;
        var baseline = database.GetMigrations().First();
        await RecordBaselineIfNeededAsync(context, baseline);
        await database.MigrateAsync();
    }

    private static async Task RecordBaselineIfNeededAsync(DbContext context, string baseline)
    {
        var database = context.Database;
        var history = context.GetService<IHistoryRepository>();

        await database.OpenConnectionAsync();
        try
        {
            // Hold the SQLite write transaction over schema verification and the history insert.
            await using var transaction = await database.BeginTransactionAsync();
            var applied = await history.GetAppliedMigrationsAsync();
            if (applied.Any(row => row.MigrationId == baseline))
            {
                return;
            }

            if (applied.Count != 0)
            {
                throw new InvalidOperationException($"Migration history does not start with {baseline}.");
            }

            var existing = await ReadSchemaAsync(database.GetDbConnection(), transaction.GetDbTransaction());
            if (existing.Count == 0)
            {
                return;
            }

            var expected = await ReadBaselineAsync(context, baseline);
            if (!existing.SequenceEqual(expected))
            {
                throw new InvalidOperationException(
                    $"The existing {context.GetType().Name} schema does not match migration {baseline}. " +
                    "The database was not baselined.");
            }

            await database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript());
            await database.ExecuteSqlRawAsync(history.GetInsertScript(new HistoryRow(baseline, ProductInfo.GetVersion())));
            await transaction.CommitAsync();
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    private static async Task<List<SchemaObject>> ReadBaselineAsync(DbContext context, string baseline)
    {
        // Build the comparison schema from the immutable migration, not the current model.
        await using var reference = new SqliteConnection("Data Source=:memory:");
        await reference.OpenAsync();
        await using var command = reference.CreateCommand();
        command.CommandText = context.GetService<IMigrator>().GenerateScript(
            toMigration: baseline, options: MigrationsSqlGenerationOptions.NoTransactions);
        await command.ExecuteNonQueryAsync();
        return await ReadSchemaAsync(reference);
    }

    private static async Task<List<SchemaObject>> ReadSchemaAsync(
        DbConnection connection, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT type, name, sql
            FROM sqlite_schema
            WHERE name NOT GLOB 'sqlite_*'
              AND name NOT IN ('__EFMigrationsHistory', '__EFMigrationsLock')
            ORDER BY type, name;
            """;

        var schema = new List<SchemaObject>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            schema.Add(new SchemaObject(reader.GetString(0), reader.GetString(1),
                reader.GetString(2).ReplaceLineEndings("\n")));
        }

        return schema;
    }

    private sealed record SchemaObject(string Type, string Name, string Sql);
}
