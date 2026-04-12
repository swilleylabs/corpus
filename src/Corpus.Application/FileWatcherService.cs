using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Corpus.Application;

public class FileWatcherService : BackgroundService
{
    private readonly ILogger<FileWatcherService> _logger;

    public FileWatcherService(ILogger<FileWatcherService> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("FileWatcherService started");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("FileWatcherService heartbeat at {Time}", DateTimeOffset.Now);

                // Put your file-watching logic here
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        catch (TaskCanceledException)
        {
            _logger.LogInformation("FileWatcherService stopping");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FileWatcherService failed");
            throw;
        }
    }
}