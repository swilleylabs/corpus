using Corpus.Core;

namespace Corpus.WebUI.Services;

public class DataProcessingService : BackgroundService
{
    private readonly ICorpusInitializer _initializer;
    private readonly ILogger<DataProcessingService> _logger;
    private readonly IConfiguration _configuration;
    private readonly Dictionary<string, DateTime> _fileTimestamps = new();
    
    private FileSystemWatcher? _watcher;
    
    public DataProcessingService(
        ICorpusInitializer initializer,
        ILogger<DataProcessingService> logger, 
        IConfiguration configuration)
    {
        _initializer = initializer;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Data Processing Service starting");
        
        // Check for data directory
        var dataDirectory = _configuration["DataDirectory"];
        if (string.IsNullOrEmpty(dataDirectory))
        {
            _logger.LogError("Data directory configuration is missing or empty");
            return;
        }

        // Check if Corpus is initialized
        var corpusDir = Path.Combine(dataDirectory, Constants.CorpusDirName);
        if (!_initializer.IsInitialized(corpusDir))
        {
            _logger.LogInformation("Corpus not initialized. Initializing...");
            _initializer.Initialize(corpusDir);
        }
        
        // Start watching for changes
        _watcher = new FileSystemWatcher(dataDirectory)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            Filter = "*.md",
            IncludeSubdirectories = true,
            EnableRaisingEvents = true
        };
        
        // Event handlers
        _watcher.Created += OnCreated;
        _watcher.Changed += OnChanged;
        _watcher.Deleted += OnDeleted;
        _watcher.Renamed += OnRenamed;
        _watcher.Error += OnError;
        
        _logger.LogInformation("File watcher started on: {Path}", dataDirectory);

        // Also use polling as fallback for Docker volume issues
        _logger.LogInformation("Starting polling watcher for Docker volume compatibility");

        // Initialize file timestamps
        foreach (var file in Directory.GetFiles(dataDirectory, "*.md", SearchOption.AllDirectories))
        {
            _fileTimestamps[file] = File.GetLastWriteTimeUtc(file);
        }

        // Keep the service running with polling
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                CheckForFileChanges(dataDirectory);
            }
            catch (TaskCanceledException)
            {
                _logger.LogInformation("Data Processing Service stopping");
                break;
            }
        }
    }

    private void CheckForFileChanges(string dataDirectory)
    {
        var currentFiles = Directory.GetFiles(dataDirectory, "*.md", SearchOption.AllDirectories).ToHashSet();
        var previousFiles = _fileTimestamps.Keys.ToHashSet();

        // Check for new files
        foreach (var file in currentFiles.Except(previousFiles))
        {
            _logger.LogInformation("File created (polling): {File}", file);
            _fileTimestamps[file] = File.GetLastWriteTimeUtc(file);
        }

        // Check for deleted files
        foreach (var file in previousFiles.Except(currentFiles))
        {
            _logger.LogInformation("File deleted (polling): {File}", file);
            _fileTimestamps.Remove(file);
        }

        // Check for modified files
        foreach (var file in currentFiles.Intersect(previousFiles))
        {
            var lastWrite = File.GetLastWriteTimeUtc(file);
            if (lastWrite != _fileTimestamps[file])
            {
                _logger.LogInformation("File changed (polling): {File}", file);
                _fileTimestamps[file] = lastWrite;
            }
        }
    }
    
    private void OnCreated(object sender, FileSystemEventArgs e) =>
        _logger.LogInformation("File created: {File}", e.FullPath);
    
    private void OnChanged(object sender, FileSystemEventArgs e) =>
        _logger.LogInformation("File changed: {File}", e.FullPath);

    private void OnDeleted(object sender, FileSystemEventArgs e) =>
        _logger.LogInformation("File deleted: {File}", e.FullPath);

    private void OnRenamed(object sender, RenamedEventArgs e) =>
        _logger.LogInformation("File renamed from {Old} to {New}", e.OldFullPath, e.FullPath);

    private void OnError(object sender, ErrorEventArgs e) =>
        _logger.LogError(e.GetException(), "File watcher error");

    public override void Dispose()
    {
        _watcher?.Dispose();
        base.Dispose();
    }
}
