namespace Corpus.WebUI.Services;

public class DataProcessingService : BackgroundService
{
    private readonly ILogger<DataProcessingService> _logger;
    private readonly IConfiguration _configuration;

    public DataProcessingService(ILogger<DataProcessingService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Data Processing Service starting");
        
        // Check if initialized
        var dataDirectory = _configuration["DataDirectory"];
        if (string.IsNullOrEmpty(dataDirectory))
        {
            _logger.LogError("Data directory configuration is missing or empty");
            return;
        }
        
        _logger.LogInformation("Data directory: {DataDirectory}", dataDirectory);
        var fileCount = Directory.GetFiles(dataDirectory, "*.md", SearchOption.AllDirectories).Length;
        _logger.LogInformation("Found {FileCount} markdown files", fileCount);

        while (!stoppingToken.IsCancellationRequested)
        {
            // Your background work here
            _logger.LogInformation("Background service running at: {time}", DateTimeOffset.Now);
            
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        
        _logger.LogInformation("Data Processing Service stopping");
    }
}
