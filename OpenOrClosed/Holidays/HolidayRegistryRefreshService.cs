using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Runs <see cref="HolidayRegistryRefresher"/> 30 seconds after start, then every
/// <see cref="HolidaysSettings.RefreshInterval"/>, and 30 seconds after a region is first used (several
/// new regions in a row give one refresh).
/// </summary>
internal sealed class HolidayRegistryRefreshService(
    HolidayRegistryRefresher refresher,
    HolidayRegionTracker tracker,
    IOptionsMonitor<HolidaysSettings> settings,
    TimeProvider time,
    ILogger<HolidayRegistryRefreshService> logger) : BackgroundService
{
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(1);

    // Task.Delay takes at most uint.MaxValue - 1 milliseconds (about 49 days).
    internal static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _regionAdded = new(0, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        tracker.RegionAdded += OnRegionAdded;
        try
        {
            await Task.Delay(Settle, time, stoppingToken).ConfigureAwait(false);
            Task? signal = null;

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnce(stoppingToken).ConfigureAwait(false);

                // One wait on the signal is kept across loops, so a region added while a timer runs
                // is not swallowed by an abandoned wait.
                signal ??= _regionAdded.WaitAsync(stoppingToken);
                var timer = Task.Delay(Interval(), time, stoppingToken);

                if (await Task.WhenAny(timer, signal).ConfigureAwait(false) == signal)
                {
                    await signal.ConfigureAwait(false);
                    signal = null;
                    await Task.Delay(Settle, time, stoppingToken).ConfigureAwait(false);
                }
                else
                {
                    await timer.ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        finally
        {
            tracker.RegionAdded -= OnRegionAdded;
        }
    }

    private async Task RunOnce(CancellationToken stoppingToken)
    {
        try
        {
            var written = await refresher.RefreshAsync(stoppingToken).ConfigureAwait(false);
            if (written > 0)
            {
                logger.LogInformation("Holiday registry refresh wrote {Count} file(s).", written);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The holiday registry refresh failed; it is retried at the next interval.");
        }
    }

    private TimeSpan Interval()
    {
        var interval = settings.CurrentValue.RefreshInterval;
        return interval < MinimumInterval ? MinimumInterval : interval > MaximumInterval ? MaximumInterval : interval;
    }

    private void OnRegionAdded()
    {
        try
        {
            _regionAdded.Release();
        }
        catch (SemaphoreFullException)
        {
            // A refresh is already due.
        }
    }

    public override void Dispose()
    {
        _regionAdded.Dispose();
        base.Dispose();
    }
}
