namespace LatestFileCopyApp.Models
{
    /// <summary>
    /// Sbox (HsmService, WCF) ayarları. Sbox'tan dönen kimlik bilgisi hedef klasöre yazarken kullanılır.
    /// IsEnabled=false ise FileTransferSettings.TargetUsername/TargetPassword kullanılır.
    /// </summary>
    public class SboxSettings
    {
        public bool IsEnabled { get; set; }

        /// <summary>Sbox servis adresi (…/HSMService.svc).</summary>
        public string ServiceUrl { get; set; } = string.Empty;

        /// <summary>Sbox servisine bağlanan kullanıcı (KullName / KullPass).</summary>
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        // Sbox'taki kaydın yeri
        public string AppName { get; set; } = string.Empty;
        public string SubAppName { get; set; } = string.Empty;
        public string SensitiveDataName { get; set; } = string.Empty;
        public string ClientIp { get; set; } = string.Empty;

        /// <summary>Boşsa ClientIp kullanılır.</summary>
        public string? ServerIp { get; set; }

        public int TimeoutSeconds { get; set; } = 30;

        /// <summary>Ağ/servis hatasında toplam deneme sayısı. Kayıt bulunamadı gibi hatalar tekrar denenmez.</summary>
        public int MaxAttempts { get; set; } = 3;
        public int RetryDelaySeconds { get; set; } = 10;

        public override string ToString() => $"{AppName}/{SubAppName}/{SensitiveDataName}";
    }
}
