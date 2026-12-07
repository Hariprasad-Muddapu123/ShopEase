using Microsoft.Data.Sqlite;
using ShopEase.Data;

if (args is not [var mvc, var catalog, var ordering, var customer, var output])
{
    Console.Error.WriteLine("Usage: ShopEase.Rollback <mvc.db> <catalog.db> <ordering.db> <customer.db> <new-candidate.db>");
    return 2;
}

try
{
    await LegacyRollbackCandidate.CreateAsync(new RollbackSnapshots(mvc, catalog, ordering, customer), output);
    Console.WriteLine($"Rollback candidate created: {Path.GetFullPath(output)}");
    return 0;
}
catch (Exception exception) when (exception is IOException or SqliteException or InvalidOperationException
    or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Could not create a rollback candidate: {exception.Message}");
    return 1;
}
