using System.Collections.Generic;
using System.IO;

namespace LatestFileCopyApp.Interfaces
{
    public interface IFileLocator
    {
        IReadOnlyList<FileInfo> GetFiles(string directory);
    }
}
