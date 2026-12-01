# LatestFileCopyApp

Birden fazla kaynak klasördeki logları tarar, aynı isimli dosyalardan en güncel olanları seçer, her kaynak klasör için bir zip oluşturur ve zip'i o job'un hedef klasörüne kopyalar.

## Kurulum

1. `appsettings.example.json` dosyasını `appsettings.json` adıyla kopyalayın ve sunucu yollarını ve kimlik bilgilerini girin. `appsettings.json` git'e eklenmez.
2. `.csproj` içinde `appsettings.json` için `CopyToOutputDirectory = PreserveNewest` ayarlı olmalıdır.

## Config

```json
"FileTransferSettings": {
  "RunTime": "13:58:00",
  "RunOnStartup": true,
  "MaxParallelJobs": 2,
  "CompressionLevel": "Optimal",
  "WorkingFolder": "",
  "Jobs": [
    { "Name": "Discovery", "SourceFolders": [ "..." ], "TargetFolder": "\\\\SERVER\\DiscoveryLog" },
    { "Name": "Smart",     "SourceFolders": [ "..." ], "TargetFolder": "\\\\SERVER\\SmartLog" }
  ]
}
```

- **Jobs**: Kaynak → hedef eşleşmeleri. Yeni bir eşleşme eklemek için kod değişikliği gerekmez.
- **MaxParallelJobs**: Aynı anda çalışacak job sayısı.
- **CompressionLevel**: `Optimal`, `Fastest`, `NoCompression` veya `SmallestSize`.
- **WorkingFolder**: Zip'lerin önce yerelde oluşturulacağı klasör. Boş bırakılırsa `%TEMP%` kullanılır.

## Akış

1. Her job için her kaynak klasör ayrı taranır ve en güncel dosyalar klasör bazında seçilir.
2. Zip'ler yerel diskte oluşturulur. Kaynaklar uygulamanın kendi kimliğiyle okunur.
3. Zip'ler hedef kullanıcı kimliğiyle (impersonation) önce `.partial` uzantısıyla kopyalanır, sonra yeniden adlandırılır.
