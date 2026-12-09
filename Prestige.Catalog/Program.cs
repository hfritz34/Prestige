using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Catalog.Discovery;

namespace Prestige.Catalog;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        try
        {
            var options = CatalogCommandOptions.Parse(args);
            if (options.Mode == "help") { Console.WriteLine(CatalogCommandOptions.Usage); return 0; }
            if (options.Mode is "search" or "fetch")
            {
                using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
                var discovery = new MusicBrainzDiscovery(http, ProviderRequestGate.ForCurrentOperator(),
                    Environment.GetEnvironmentVariable("PRESTIGE_MUSICBRAINZ_USER_AGENT"));
                if (options.Mode == "search")
                    Console.WriteLine(JsonSerializer.Serialize(await discovery.SearchAsync(options.Value, options.Artist, cancellation.Token), JsonOptions));
                else
                {
                    var release = await discovery.FetchToFileAsync(options.Value, options.Output!, cancellation.Token);
                    Console.WriteLine(JsonSerializer.Serialize(new { file = Path.GetFullPath(options.Output!), release }, JsonOptions));
                }
                return 0;
            }
            var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidDataException("Set ConnectionStrings__Postgres to the migrated catalog database.");
            await using var input = File.OpenRead(options.Value);
            if (input.Length > MusicBrainzReleaseParser.MaxBytes) throw new InvalidDataException("Release file exceeds 2 MiB.");
            await using var db = new PostgresPrestigeContext(new DbContextOptionsBuilder<PostgresPrestigeContext>()
                .UseNpgsql(connection, builder => builder.SetPostgresVersion(15, 0).CommandTimeout(60)).Options);
            if ((await db.Database.GetPendingMigrationsAsync(cancellation.Token)).Any())
                throw new InvalidDataException("Catalog migrations are pending. Apply them before running this command.");
            var result = await new CatalogReleaseImporter(db).ImportAsync(input, options.Apply, cancellation.Token);
            Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            return 0;
        }
        catch (InvalidDataException exception) { Console.Error.WriteLine(exception.Message); return 2; }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Command cancelled. If the import outcome is uncertain, retry the same file.");
            return 130;
        }
        catch (OperationCanceledException) { Console.Error.WriteLine("Discovery timed out. No retry was sent."); return 1; }
        catch (HttpRequestException exception)
        {
            var reason = exception.StatusCode is { } status ? $"HTTP {(int)status}" : exception.HttpRequestError.ToString();
            Console.Error.WriteLine($"Provider request failed ({reason}). No retry was sent; check access and try later.");
            return 1;
        }
        catch (IOException) { Console.Error.WriteLine("Could not read or write the release file or provider budget state."); return 2; }
        catch (UnauthorizedAccessException) { Console.Error.WriteLine("Release file or provider budget state is not accessible."); return 2; }
        catch (Exception)
        {
            // Never echo connection strings, credentials, SQL parameters, or raw provider documents.
            Console.Error.WriteLine("Command failed. Check configuration and connectivity. Re-running the same import file is safe if the commit outcome was uncertain.");
            return 1;
        }
    }
}
