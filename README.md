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
  "DryRun": false,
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
- **SubFolder** (job bazında): Dosyalar her kaynak klasörün altındaki bu klasörde aranır (örn. `Script`). Zip adı yine kaynak klasörün adından oluşur: `...\smartqlikengine03.xxx.com\Script` → `smartqlikengine03.xxx.com_20261201_152000.zip`. Boş bırakılırsa dosyalar doğrudan kaynak klasörde aranır.
- **MaxParallelJobs**: Aynı anda çalışacak job sayısı.
- **CompressionLevel**: `Optimal`, `Fastest`, `NoCompression` veya `SmallestSize`.
- **DryRun**: `true` olduğunda hiçbir zip oluşturulmaz ve hiçbir şey kopyalanmaz. Uygulama hangi dosyaların hangi zip'e gireceğini ve hedef yolunu loglar, hedef klasöre erişimi (kimlik bilgileriyle) kontrol eder, bir kez çalışıp kapanır. Config'i değiştirmeden komut satırından da açılabilir:
  ```
  LatestFileCopyApp.exe --FileTransferSettings:DryRun=true
  ```
- **WorkingFolder**: Zip'lerin önce yerelde oluşturulacağı klasör. Boş bırakılırsa `%TEMP%` kullanılır.

## Sbox

Hedef klasöre yazan kullanıcının kimlik bilgisi Sbox'tan (HsmService, WCF) alınır.
Kullanım şekli `universe-object-mapping` reposundaki `unv-csharp` ile aynıdır.

- `SboxSettings:IsEnabled=true`: Kimlik `AppName/SubAppName/SensitiveDataName` kaydından okunur. Kaydın değeri `kullanici;sifre` formatında olmalıdır (`DOMAIN\kullanici` de olabilir).
- Sbox'a erişilemezse `MaxAttempts` kadar tekrar denenir. Kayıt bulunamaz, Sbox hata mesajı döner ya da değer yanlış formatta olursa tekrar denenmez ve aktarım çalıştırılmaz; eski şifreyle deneme yapılmaz.
- `IsEnabled=false`: `FileTransferSettings:TargetUsername/TargetPassword/TargetDomain` kullanılır.
- Kontrol etmek için dry run çalıştırın. Log'da `Sbox credential received ... (user: ...)` ve `Target folder ... is reachable` satırları görünmelidir. Şifre loglanmaz.
- WCF proxy kurulumu: [Sbox/README.md](Sbox/README.md)

## Akış

Zip adı: `<node adı>_<yyyyMMdd_HHmmss>.zip`. Node adı, kaynak klasörün tam adıdır (`smartqlikengine03.xxx.com` → `smartqlikengine03.xxx.com_20261201_152000.zip`). Aynı çalıştırmadaki tüm zip'ler aynı zaman damgasını taşır.

1. Her job için her kaynak klasör ayrı taranır ve en güncel dosyalar klasör bazında seçilir.
2. Zip'ler yerel diskte oluşturulur. Kaynaklar uygulamanın kendi kimliğiyle okunur.
3. Zip'ler hedef kullanıcı kimliğiyle (impersonation) önce `.partial` uzantısıyla kopyalanır, sonra yeniden adlandırılır.
