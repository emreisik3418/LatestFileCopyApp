using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LatestFileCopyApp.Interfaces;
using Microsoft.Extensions.Logging;

namespace LatestFileCopyApp.Services
{
    public class PhysicalFileLocator : IFileLocator
    {
        private static readonly EnumerationOptions Options = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
        };

        private readonly ILogger<PhysicalFileLocator> _logger;

        public PhysicalFileLocator(ILogger<PhysicalFileLocator> logger)
        {
            _logger = logger;
        }

        public IReadOnlyList<FileInfo> GetFiles(string directory)
        {
            try
            {
                var dirInfo = new DirectoryInfo(directory);
                if (!dirInfo.Exists)
                {
                    _logger.LogWarning("Directory '{Directory}' does not exist or is not reachable.", directory);
                    return Array.Empty<FileInfo>();
                }

                // EnumerateFiles, dosya bilgilerini (boyut, tarih) listeleme sırasında doldurur;
                // ayrıca dosya başına disk/ağ çağrısı yapılmaz.
                var files = dirInfo.EnumerateFiles("*", Options).ToList();

                _logger.LogInformation("Found {Count} files in directory '{Directory}'.", files.Count, directory);
                return files;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Could not list files in '{Directory}'.", directory);
                return Array.Empty<FileInfo>();
            }
        }
    }
}
