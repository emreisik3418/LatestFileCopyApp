using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Principal;
using LatestFileCopyApp.Interfaces;
using LatestFileCopyApp.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SimpleImpersonation;

namespace LatestFileCopyApp.Services
{
    [SupportedOSPlatform("windows")]
    public class PhysicalFileCopier : IFileCopier
    {
        private const int BufferSize = 1024 * 1024; // 1 MB

        private readonly ILogger<PhysicalFileCopier> _logger;
        private readonly IOptionsMonitor<FileTransferSettings> _settings;

        public PhysicalFileCopier(ILogger<PhysicalFileCopier> logger, IOptionsMonitor<FileTransferSettings> settings)
        {
            _logger = logger;
            _settings = settings;
        }

        public JobResult ZipAndCopy(
            TransferJob job,
            IReadOnlyDictionary<string, IReadOnlyList<FileInfo>> filesBySource,
            string? overrideUsername = null,
            string? overridePassword = null)
        {
            var settings = _settings.CurrentValue;
            var result = new JobResult(job.Name);

            // Aynı çalıştırmadaki tüm zip'ler aynı zaman damgasını taşır
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            if (settings.DryRun)
            {
                DryRun(job, filesBySource, timestamp, settings, overrideUsername, overridePassword, result);
                return result;
            }

            var workRoot = string.IsNullOrWhiteSpace(settings.WorkingFolder) ? Path.GetTempPath() : settings.WorkingFolder;
            var workDir = Path.Combine(workRoot, "LatestFileCopyApp", $"{job.Name}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(workDir);

            try
            {
                // 1) Zip'leri YEREL diskte oluştur. Kaynaklar uygulamanın kendi kimliğiyle okunur.
                var localZips = new List<string>();
                foreach (var (sourcePath, files) in filesBySource)
                {
                    var zipPath = BuildZip(job.Name, sourcePath, files, workDir, timestamp, settings.CompressionLevel, result);
                    if (zipPath != null)
                        localZips.Add(zipPath);
                }

                if (localZips.Count == 0)
                {
                    _logger.LogWarning("[{Job}] No zip was created, nothing to publish.", job.Name);
                    return result;
                }

                // 2) Hazır zip'leri tek seferde hedefe gönder (impersonation sadece bu adımda).
                RunAsTargetUser(settings, overrideUsername, overridePassword,
                    () => PublishZips(job, localZips, result));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[{Job}] Zip/copy failed.", job.Name);
                result.Errors.Add(ex.Message);
            }
            finally
            {
                try { Directory.Delete(workDir, recursive: true); }
                catch (Exception ex) { _logger.LogWarning(ex, "[{Job}] Could not clean working folder '{Dir}'.", job.Name, workDir); }
            }

            return result;
        }

        private string? BuildZip(
            string jobName,
            string sourcePath,
            IReadOnlyList<FileInfo> files,
            string workDir,
            string timestamp,
            CompressionLevel level,
            JobResult result)
        {
            var zipFileName = GetZipFileName(sourcePath, timestamp);
            var zipPath = Path.Combine(workDir, zipFileName);
            int added = 0;

            try
            {
                using (var zipStream = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize))
                using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
                {
                    foreach (var file in files)
                    {
                        try
                        {
                            // FileShare.ReadWrite: o an yazılmakta olan (Qlik'in açık tuttuğu) log dosyaları da okunabilir.
                            // CreateEntryFromFile bunu desteklemediği için kilitli dosyalarda hata veriyordu.
                            using var source = new FileStream(
                                file.FullName, FileMode.Open, FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);

                            var entry = archive.CreateEntry(file.Name, level);
                            entry.LastWriteTime = file.LastWriteTime;

                            using var entryStream = entry.Open();
                            source.CopyTo(entryStream, BufferSize);

                            added++;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            result.FilesFailed++;
                            _logger.LogError(ex, "[{Job}] Failed to add '{FileName}' to zip '{ZipFileName}'.", jobName, file.Name, zipFileName);
                        }
                    }
                }

                if (added == 0)
                {
                    File.Delete(zipPath);
                    return null;
                }

                result.ZipsCreated++;
                result.FilesZipped += added;
                _logger.LogInformation("[{Job}] Created zip '{ZipFileName}' with {Count} files from '{SourcePath}'.",
                    jobName, zipFileName, added, sourcePath);
                return zipPath;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Zip failed for '{sourcePath}': {ex.Message}");
                _logger.LogError(ex, "[{Job}] Failed to create zip '{ZipFileName}' for folder '{SourcePath}'.", jobName, zipFileName, sourcePath);
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { /* ignore */ }
                return null;
            }
        }

        /// <summary>
        /// Node adı = kaynak klasörün tam adı (örn. "smartqlikengine03.xxx.com").
        /// </summary>
        internal static string GetNodeName(string sourcePath)
            => new DirectoryInfo(sourcePath.TrimEnd('\\', '/')).Name;

        /// <summary>Örn: smartqlikengine03.xxx.com_20261201_152000.zip</summary>
        internal static string GetZipFileName(string sourcePath, string timestamp)
            => $"{GetNodeName(sourcePath)}_{timestamp}.zip";

        private void DryRun(
            TransferJob job,
            IReadOnlyDictionary<string, IReadOnlyList<FileInfo>> filesBySource,
            string timestamp,
            FileTransferSettings settings,
            string? overrideUsername,
            string? overridePassword,
            JobResult result)
        {
            foreach (var (sourcePath, files) in filesBySource)
            {
                var zipFileName = GetZipFileName(sourcePath, timestamp);
                var totalBytes = files.Sum(f => f.Length);

                _logger.LogInformation("[DRY RUN][{Job}] Would create '{Zip}' -> '{Target}' with {Count} files ({SizeMb:F1} MB) from '{Source}':",
                    job.Name, zipFileName, Path.Combine(job.TargetFolder, zipFileName), files.Count, totalBytes / 1024d / 1024d, sourcePath);

                foreach (var file in files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                {
                    _logger.LogInformation("[DRY RUN][{Job}]    {FileName}  ({SizeKb:N0} KB, {LastWrite:yyyy-MM-dd HH:mm:ss})",
                        job.Name, file.Name, file.Length / 1024d, file.LastWriteTime);
                }

                result.ZipsCreated++;
                result.FilesZipped += files.Count;
            }

            // Hedefe yazmadan, sadece erişilebilirliği ve kimlik bilgilerini kontrol et
            try
            {
                bool exists = false;
                RunAsTargetUser(settings, overrideUsername, overridePassword,
                    () => exists = Directory.Exists(job.TargetFolder));

                if (exists)
                    _logger.LogInformation("[DRY RUN][{Job}] Target folder '{Target}' is reachable.", job.Name, job.TargetFolder);
                else
                    _logger.LogWarning("[DRY RUN][{Job}] Target folder '{Target}' does not exist or is not reachable (a real run would try to create it).",
                        job.Name, job.TargetFolder);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Target check failed: {ex.Message}");
                _logger.LogError(ex, "[DRY RUN][{Job}] Could not access target folder '{Target}' (check credentials).", job.Name, job.TargetFolder);
            }
        }

        private void PublishZips(TransferJob job, List<string> localZips, JobResult result)
        {
            Directory.CreateDirectory(job.TargetFolder); // varsa bir şey yapmaz

            foreach (var localZip in localZips)
            {
                var name = Path.GetFileName(localZip);
                var finalPath = Path.Combine(job.TargetFolder, name);
                var partialPath = finalPath + ".partial";

                try
                {
                    // Önce geçici adla kopyala, sonra yeniden adlandır:
                    // hedefte yarım kalmış bozuk zip görünmez.
                    File.Copy(localZip, partialPath, overwrite: true);
                    File.Move(partialPath, finalPath, overwrite: true);

                    result.ZipsPublished++;
                    _logger.LogInformation("[{Job}] Published '{Zip}' to '{Target}'.", job.Name, name, job.TargetFolder);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"Publish failed for '{name}': {ex.Message}");
                    _logger.LogError(ex, "[{Job}] Failed to publish '{Zip}' to '{Target}'.", job.Name, name, job.TargetFolder);
                    try { if (File.Exists(partialPath)) File.Delete(partialPath); } catch { /* ignore */ }
                }
            }
        }

        private void RunAsTargetUser(FileTransferSettings settings, string? overrideUsername, string? overridePassword, Action action)
        {
            var username = string.IsNullOrWhiteSpace(overrideUsername) ? settings.TargetUsername : overrideUsername;
            var password = string.IsNullOrWhiteSpace(overridePassword) ? settings.TargetPassword : overridePassword;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                action();
                return;
            }

            var domain = string.IsNullOrWhiteSpace(settings.TargetDomain) ? "." : settings.TargetDomain;

            // Sbox'tan "DOMAIN\kullanici" formatında gelirse domain oradan alınır
            int slash = username.IndexOf('\\');
            if (slash > 0 && slash < username.Length - 1)
            {
                domain = username[..slash];
                username = username[(slash + 1)..];
            }
            _logger.LogInformation("Impersonating user {Domain}\\{Username} for writing to target folder.", domain, username);

            // NewCredentials: yerel erişim mevcut kimlikle, ağ erişimi verilen kimlikle yapılır.
            var credentials = new UserCredentials(domain, username, password);
            using var token = credentials.LogonUser(LogonType.NewCredentials);
            WindowsIdentity.RunImpersonated(token, action);
        }
    }
}
