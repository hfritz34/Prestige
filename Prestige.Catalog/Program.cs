using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;

if (args.Length == 1 && args[0] == "--help")
{
    Console.WriteLine("Usage: Prestige.Catalog --file <musicbrainz-release.json> [--apply]\nDefaults to a read-only preview. Set ConnectionStrings__Postgres. Apply migrations separately first.");
    return 0;
}
if (args.Length is not (2 or 3) || args[0] != "--file" || (args.Length == 3 && args[2] != "--apply"))
{
    Console.Error.WriteLine("Usage: Prestige.Catalog --file <musicbrainz-release.json> [--apply]");
    return 2;
}
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres");
if (string.IsNullOrWhiteSpace(connection))
{
    Console.Error.WriteLine("Set ConnectionStrings__Postgres to the migrated catalog database.");
    return 2;
}
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
try
{
    await using var input = File.OpenRead(args[1]);
    if (input.Length > MusicBrainzReleaseParser.MaxBytes) throw new InvalidDataException("Release file exceeds 2 MiB.");
    await using var db = new PostgresPrestigeContext(new DbContextOptionsBuilder<PostgresPrestigeContext>()
        .UseNpgsql(connection, options => options.SetPostgresVersion(15, 0).CommandTimeout(60)).Options);
    if ((await db.Database.GetPendingMigrationsAsync(cancellation.Token)).Any())
    {
        Console.Error.WriteLine("Catalog migrations are pending. Apply them before running this command.");
        return 2;
    }
    var result = await new CatalogReleaseImporter(db).ImportAsync(input, args.Length == 3, cancellation.Token);
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
    return 0;
}
catch (InvalidDataException exception) { Console.Error.WriteLine(exception.Message); return 2; }
catch (OperationCanceledException) { Console.Error.WriteLine("Import cancelled. No partial release was committed."); return 130; }
catch (IOException) { Console.Error.WriteLine("Could not read the release file."); return 2; }
catch (Exception)
{
    // Never echo connection strings, credentials, SQL parameters, or a supplied file's private fields.
    Console.Error.WriteLine("Import failed. Check database connectivity and migrations. Re-running the same file is safe if the commit outcome was uncertain.");
    return 1;
}
