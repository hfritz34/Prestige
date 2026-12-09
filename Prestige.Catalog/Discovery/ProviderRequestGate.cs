using System.Text.Json;

namespace Prestige.Catalog.Discovery;

/// <summary>Coordinates this operator tool on one machine/account, not a distributed public service.</summary>
public sealed class ProviderRequestGate(string directory)
{
    public const int DailyLimit = 100;
    private static readonly TimeSpan Spacing = TimeSpan.FromMilliseconds(1100);
    private sealed record State(DateTimeOffset LastRequest, int RequestsToday);

    public static ProviderRequestGate ForCurrentOperator()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new InvalidDataException("A persistent local application-data directory is required for the discovery budget.");
        return new(Path.Combine(root, "Prestige", "catalog-discovery"));
    }

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> request, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        FileStream lease;
        while (true)
        {
            deadline.Token.ThrowIfCancellationRequested();
            try
            {
                // Never delete the lock file: all processes must lock the same inode.
                lease = new FileStream(Path.Combine(directory, "requests.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
                break;
            }
            catch (IOException) { await Task.Delay(100, deadline.Token); }
        }
        await using (lease)
        {
            var statePath = Path.Combine(directory, "requests.json");
            State? state = null;
            if (File.Exists(statePath))
            {
                if (new FileInfo(statePath).Length is <= 0 or > 1024)
                    throw new InvalidDataException("The provider request budget file needs operator review.");
                try { state = JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(statePath, deadline.Token)); }
                catch (JsonException) { throw new InvalidDataException("The provider request budget file needs operator review."); }
                if (state is null || state.RequestsToday is < 1 or > DailyLimit || state.LastRequest.Offset != TimeSpan.Zero
                    || state.LastRequest == default || state.LastRequest > DateTimeOffset.UtcNow)
                    throw new InvalidDataException("The provider request budget or system clock needs operator review.");
            }
            var now = DateTimeOffset.UtcNow;
            var count = state?.LastRequest.Date == now.Date ? state.RequestsToday : 0;
            if (count >= DailyLimit)
                throw new InvalidDataException("The operator's 100-request UTC daily discovery budget is exhausted.");
            if (state is not null && state.LastRequest + Spacing > now)
                await Task.Delay(state.LastRequest + Spacing - now, deadline.Token);
            now = DateTimeOffset.UtcNow;
            count = state?.LastRequest.Date == now.Date ? state.RequestsToday : 0;
            // Reserve before sending; failures still consume budget. Atomic replacement survives interrupted writes.
            var temporary = Path.Combine(directory, $"requests-{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await JsonSerializer.SerializeAsync(output, new State(now, count + 1), cancellationToken: deadline.Token);
                    output.Flush(flushToDisk: true);
                }
                File.Move(temporary, statePath, overwrite: true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            // Keep the lease until the request completes, including body reads. No automatic retries.
            return await request(deadline.Token);
        }
    }
}
