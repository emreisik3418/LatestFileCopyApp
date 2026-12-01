using System;
using System.Collections.Generic;
using System.IO;
using LatestFileCopyApp.Interfaces;

namespace LatestFileCopyApp.Services
{
    public class LatestFileSelector : ILatestFileSelector
    {
        /// <summary>
        /// Aynı ön eke sahip dosyalardan en son değişeni seçer.
        /// Tek geçişte (O(n)) çalışır; grup başına sıralama yapmaz.
        /// </summary>
        public IReadOnlyList<FileInfo> SelectLatestUniqueFiles(IEnumerable<FileInfo> files)
        {
            var latest = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var key = GetFilePrefix(file.Name);
                if (!latest.TryGetValue(key, out var current) ||
                    file.LastWriteTimeUtc > current.LastWriteTimeUtc)
                {
                    latest[key] = file;
                }
            }

            return new List<FileInfo>(latest.Values);
        }

        private static string GetFilePrefix(string fileName)
        {
            int index = fileName.IndexOf('.');
            // '.' öncesini döndür, yoksa tam adı döndür
            return index > 0 ? fileName[..index] : fileName;
        }
    }
}
