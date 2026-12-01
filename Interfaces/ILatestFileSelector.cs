using System.Collections.Generic;
using System.IO;

namespace LatestFileCopyApp.Interfaces
{
    public interface ILatestFileSelector
    {
        IReadOnlyList<FileInfo> SelectLatestUniqueFiles(IEnumerable<FileInfo> files);
    }
}
