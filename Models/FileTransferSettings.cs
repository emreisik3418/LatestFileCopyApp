using System.Collections.Generic;
using System.IO.Compression;

namespace LatestFileCopyApp.Models
{
    public class FileTransferSettings
    {
        /// <summary>Kaynak -> hedef eşleşmeleri. Her job kendi hedefine gider.</summary>
        public List<TransferJob> Jobs { get; set; } = new();

        // Ortak hedef kimlik bilgileri (Sbox'tan gelen değer varsa onlar önceliklidir)
        public string? TargetUsername { get; set; }
        public string? TargetPassword { get; set; }
        public string? TargetDomain { get; set; }

        public string RunTime { get; set; } = "23:00";
        public bool RunOnStartup { get; set; } = true;

        /// <summary>Aynı anda çalışacak job sayısı.</summary>
        public int MaxParallelJobs { get; set; } = 2;

        /// <summary>Optimal | Fastest | NoCompression | SmallestSize</summary>
        public CompressionLevel CompressionLevel { get; set; } = CompressionLevel.Optimal;

        /// <summary>Zip'lerin önce yerelde oluşturulacağı klasör. Boşsa %TEMP% kullanılır.</summary>
        public string? WorkingFolder { get; set; }

        /// <summary>
        /// true ise hiçbir dosya oluşturulmaz veya kopyalanmaz; sadece ne yapılacağı loglanır.
        /// Uygulama tek bir çalıştırmadan sonra kapanır.
        /// Komut satırından: --FileTransferSettings:DryRun=true
        /// </summary>
        public bool DryRun { get; set; }
    }

    public class TransferJob
    {
        public string Name { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public List<string> SourceFolders { get; set; } = new();

        /// <summary>
        /// Dosyaların bulunduğu alt klasör (örn. "Script"). Her kaynak klasörün altında aranır.
        /// Zip adı alt klasörden değil, kaynak (node) klasörün adından oluşturulur.
        /// Boşsa dosyalar doğrudan kaynak klasörde aranır.
        /// </summary>
        public string? SubFolder { get; set; }
        public string TargetFolder { get; set; } = string.Empty;
    }
}
