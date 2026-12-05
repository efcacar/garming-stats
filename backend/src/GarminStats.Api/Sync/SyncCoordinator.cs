using Microsoft.EntityFrameworkCore;
using System.Threading.Channels;

namespace GarminStats.Api.Sync;

public interface ISyncQueue
{
    /// <summary>Claims the user's sync slot and queues the job. False when a sync is already running (or not connected).</summary>
    Task<bool> TryEnqueueAsync(SyncRequest request);
}

/// <summary>Runs syncs in the background (bounded concurrency) so HTTP requests return immediately.</summary>
public sealed class SyncCoordinator(IServiceScopeFactory scopes, ILogger<SyncCoordinator> log) : BackgroundService, ISyncQueue
{
    private readonly Channel<SyncRequest> _queue = Channel.CreateBounded<SyncRequest>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.Wait });
    private const int Workers = 2;

    public async Task<bool> TryEnqueueAsync(SyncRequest request)
    {
        using var scope = scopes.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<SyncService>();
        if (!await svc.TryBeginAsync(request.UserId)) return false;
        if (!_queue.Writer.TryWrite(request))
        {
            await svc.RunAsync(request with { }, new CancellationToken(true)); // releases the slot
            return false;
        }
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Syncs interrupted by a restart leave their slot claimed; free them (single-instance deployment).
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Data.AppDbContext>();
            await db.GarminConnections.Where(c => c.SyncRunning)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncRunning, false).SetProperty(c => c.SyncStartedAt, (DateTime?)null), stoppingToken);
        }
        await Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(() => WorkAsync(stoppingToken), stoppingToken)));
    }

    private async Task WorkAsync(CancellationToken ct)
    {
        await foreach (var req in _queue.Reader.ReadAllAsync(ct))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SyncService>().RunAsync(req, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Sync job crashed for user {UserId}", req.UserId);
            }
        }
    }
}
