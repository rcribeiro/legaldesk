namespace LegalDesk.Host.Worker;

/// <summary>
/// Placeholder job proving the worker runs. The job library (Quartz.NET or a PostgreSQL queue, ADR-0005)
/// is chosen when the first real job arrives.
/// </summary>
internal sealed partial class Heartbeat(ILogger<Heartbeat> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            LogAlive();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Worker alive")]
    private partial void LogAlive();
}
