using System.Collections.Generic;
using System.IO;
using LatestFileCopyApp.Models;

namespace LatestFileCopyApp.Interfaces
{
    public interface IFileCopier
    {
        /// <summary>
        /// Her kaynak klasör için bir zip oluşturur ve job'un hedef klasörüne gönderir.
        /// </summary>
        JobResult ZipAndCopy(
            TransferJob job,
            IReadOnlyDictionary<string, IReadOnlyList<FileInfo>> filesBySource,
            string? overrideUsername = null,
            string? overridePassword = null);
    }
}
