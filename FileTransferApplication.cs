using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LatestFileCopyApp.Interfaces;
using LatestFileCopyApp.Models;
using LatestFileCopyApp.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LatestFileCopyApp
{
    public class FileTransferApplication : BackgroundService
    {
        private static readonly TimeSpan DefaultRunTime = new(23, 0, 0);

        private readonly IOptionsMonitor<FileTransferSettings> _settings;
        private readonly IFileLocator _fileLocator;
        private readonly ILatestFileSelector _latestFileSelector;
        private readonly IFileCopier _fileCopier;
        private readonly ISboxCredentialProvider _sboxCredentialProvider;
        private readonly ILogger<FileTransferApplication> _logger;
        private readonly IHostApplicationLifetime _lifetime;

        public FileTransferApplication(
            IOptionsMonitor<FileTransferSettings> settings,
            IFileLocator fileLocator,
            ILatestFileSelector latestFileSelector,
            IFileCopier fileCopier,
            ISboxCredentialProvider sboxCredentialProvider,
            ILogger<FileTransferApplication> logger,
            IHostApplicationLifetime lifetime)
        {
            _settings = settings;
            _fileLocator = fileLocator;
            _latestFileSelector = latestFileSelector;
            _fileCopier = fileCopier;
            _sboxCredentialProvider = sboxCredentialProvider;
            _logger = logger;
            _lifetime = lifetime;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("File transfer background service is starting.");

            if (_settings.CurrentValue.DryRun)
            {
                // Dry run: zamanlamayı beklemeden bir kez çalış, hiçbir şey yazma, sonra kapan
                _logger.LogWarning("DRY RUN mode is enabled. No files will be created or copied.");
                await SafeExecuteAsync(stoppingToken);
                _logger.LogWarning("DRY RUN completed. Stopping application.");
                _lifetime.StopApplication();
                return;
            }

            if (_settings.CurrentValue.RunOnStartup)
            {
                _logger.LogInformation("RunOnStartup is enabled. Executing initial file transfer immediately...");
                await SafeExecuteAsync(stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var delay = GetDelayToNextRunTime();
                    _logger.LogInformation("Next file transfer is scheduled at {NextRunTime:yyyy-MM-dd HH:mm:ss} (in {Delay}).",
                        DateTime.Now.Add(delay), delay.ToString(@"hh\:mm\:ss"));

                    await Task.Delay(delay, stoppingToken);

                    _logger.LogInformation("Executing scheduled file transfer at {Time}...", DateTime.Now);
                    await SafeExecuteAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("File transfer service task was cancelled. Stopping gracefully.");
                    break;
                }
            }
        }

        private async Task SafeExecuteAsync(CancellationToken ct)
        {
            try
            {
                await ExecuteFileTransferAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unexpected error occurred during file transfer.");
            }
        }

        private TimeSpan GetDelayToNextRunTime()
        {
            var runTime = _settings.CurrentValue.RunTime;
            if (!TimeSpan.TryParse(runTime, out var targetTime))
            {
                _logger.LogWarning("Invalid RunTime format in configuration '{RunTime}'. Defaulting to {Default}.", runTime, DefaultRunTime);
                targetTime = DefaultRunTime;
            }

            var now = DateTime.Now;
            var nextRun = now.Date.Add(targetTime);

            // Hedef saat bugün geçtiyse (veya tam şu an ise) yarına planla
            if (nextRun <= now)
                nextRun = nextRun.AddDays(1);

            return nextRun - now;
        }

        private async Task ExecuteFileTransferAsync(CancellationToken ct)
        {
            var settings = _settings.CurrentValue; // reloadOnChange ile güncel config
            var jobs = settings.Jobs?.Where(j => j.Enabled).ToList() ?? new List<TransferJob>();

            if (jobs.Count == 0)
            {
                _logger.LogWarning("No enabled jobs configured. Please check 'FileTransferSettings:Jobs' in appsettings.json.");
                return;
            }

            // Kimlik bilgisi tüm job'lar için bir kez alınır.
            // Sbox kapalıysa null döner ve FileTransferSettings.TargetUsername/TargetPassword kullanılır.
            // Sbox açık ama kimlik alınamazsa çalıştırma durdurulur (eski/yanlış şifreyle denenmez).
            Credential? sboxCreds;
            try
            {
                sboxCreds = await _sboxCredentialProvider.GetCredentialsAsync(ct);
            }
            catch (SboxCredentialException ex)
            {
                _logger.LogError(ex, "Could not get target credentials from Sbox. Transfer skipped: {Error}", ex.Message);
                return;
            }

            string? username = sboxCreds?.Username;
            string? password = sboxCreds?.Password;

            var stopwatch = Stopwatch.StartNew();
            var parallelism = Math.Max(1, settings.MaxParallelJobs);
            _logger.LogInformation("Starting {Count} job(s) with parallelism {Parallelism}...", jobs.Count, parallelism);

            using var throttler = new SemaphoreSlim(parallelism);

            var tasks = jobs.Select(async job =>
            {
                await throttler.WaitAsync(ct);
                try
                {
                    // Dosya ve zip işlemleri senkron; impersonation thread'e bağlı olduğu için
                    // her job kendi thread'inde baştan sona çalışır.
                    return await Task.Run(() => RunJob(job, username, password, ct), ct);
                }
                finally
                {
                    throttler.Release();
                }
            });

            var results = await Task.WhenAll(tasks);
            stopwatch.Stop();

            LogSummary(results, stopwatch.Elapsed);
        }

        private JobResult RunJob(TransferJob job, string? username, string? password, CancellationToken ct)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(job.TargetFolder))
                    return JobResult.Failed(job.Name, "TargetFolder is not configured.");

                if (job.SourceFolders == null || job.SourceFolders.Count == 0)
                    return JobResult.Failed(job.Name, "No source folders configured.");

                _logger.LogInformation("[{Job}] Scanning {Count} source folder(s)...", job.Name, job.SourceFolders.Count);

                // En güncel dosya seçimi KAYNAK KLASÖR BAŞINA yapılır.
                // (Eskiden tüm klasörler birlikte gruplanıyordu; farklı engine'lerde aynı isimli
                //  log varsa sadece en yenisi kalıyor, diğer engine'lerin logu kayboluyordu.)
                var filesBySource = new Dictionary<string, IReadOnlyList<FileInfo>>(StringComparer.OrdinalIgnoreCase);

                foreach (var source in job.SourceFolders.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    ct.ThrowIfCancellationRequested();

                    // Dosyalar node klasörünün altındaki alt klasörde olabilir (örn. ...\smartqlikengine03.xxx.com\Script).
                    // Zip adı yine node klasöründen (source) alınır, alt klasörden değil.
                    var scanPath = string.IsNullOrWhiteSpace(job.SubFolder)
                        ? source
                        : Path.Combine(source, job.SubFolder);

                    var allFiles = _fileLocator.GetFiles(scanPath);
                    if (allFiles.Count == 0)
                        continue;

                    var latest = _latestFileSelector.SelectLatestUniqueFiles(allFiles);
                    _logger.LogInformation("[{Job}] '{ScanPath}': {Total} files -> {Unique} latest unique files.",
                        job.Name, scanPath, allFiles.Count, latest.Count);

                    filesBySource[source] = latest;
                }

                if (filesBySource.Count == 0)
                {
                    _logger.LogInformation("[{Job}] No files found in any of the configured source folders.", job.Name);
                    return new JobResult(job.Name);
                }

                return _fileCopier.ZipAndCopy(job, filesBySource, username, password);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[{Job}] Job failed.", job.Name);
                return JobResult.Failed(job.Name, ex.Message);
            }
        }

        private void LogSummary(IEnumerable<JobResult> results, TimeSpan elapsed)
        {
            var title = _settings.CurrentValue.DryRun ? "DRY RUN SUMMARY" : "TRANSFER SUMMARY";
            _logger.LogInformation("=== {Title} ({Elapsed:mm\\:ss}) ===", title, elapsed);
            foreach (var r in results)
            {
                if (r.Success && _settings.CurrentValue.DryRun)
                {
                    _logger.LogInformation("[{Job}] Would publish {Zips} zip(s) with {Files} file(s).",
                        r.JobName, r.ZipsCreated, r.FilesZipped);
                }
                else if (r.Success)
                {
                    _logger.LogInformation("[{Job}] OK - {Zips} zip(s), {Files} file(s) published.",
                        r.JobName, r.ZipsPublished, r.FilesZipped);
                }
                else
                {
                    _logger.LogWarning("[{Job}] COMPLETED WITH ERRORS - {Published}/{Created} zip(s) published, {Failed} file(s) failed. Errors: {Errors}",
                        r.JobName, r.ZipsPublished, r.ZipsCreated, r.FilesFailed, string.Join(" | ", r.Errors));
                }
            }
            _logger.LogInformation("======================================");
        }
    }
}
