# Sbox proxy

`SboxCredentialProvider`, `LatestFileCopyApp.Sbox` namespace'indeki WCF istemci sınıflarını kullanır
(`HsmServiceClient`, `OpSysSensDataNameRequest`, `OpRequestDVO`, `OpSysSensDataListDVO`).
Bu sınıflar **elle yazılmaz**, Sbox WSDL'inden üretilir ve `Sbox\HsmServiceProxy.cs` dosyasına konur.
Dosya `.gitignore`'dadır (servis sözleşmesi ortama özel). Proje bu dosya olmadan derlenmez.

## 1. NuGet paketleri (.NET 8 WCF istemcisi)

- `System.ServiceModel.Http`
- `System.ServiceModel.Primitives`

İkisinin de aynı sürümü seçilmeli (8.x).

## 2. Proxy'yi üretme

**Yol A — Visual Studio:** Proje → sağ tık → Add → Service Reference → **WCF Web Service** →
adres: `<Sbox endpoint>?wsdl` → Namespace: `LatestFileCopyApp.Sbox` → Finish.
Üretilen `Reference.cs` dosyasını `Sbox\HsmServiceProxy.cs` olarak taşıyabilirsiniz (zorunlu değil, namespace yeterli).

**Yol B — komut satırı:**

```
dotnet tool install --global dotnet-svcutil
tools\generate-sbox-proxy.bat "<Sbox endpoint>?wsdl"
```

## Notlar

- Daha önce projede başka bir namespace ile üretilmiş proxy varsa, yeniden üretmek yerine
  `Services\SboxCredentialProvider.cs` içindeki `using LatestFileCopyApp.Sbox;` satırını o namespace ile değiştirin.
- Kod, .NET 8 proxy'sinin varsayılan **async** metodunu (`GetParametersWithNameAsync`) kullanır.
- Sbox'taki değer `kullanici;sifre` formatında olmalıdır. Kullanıcı `DOMAIN\kullanici` şeklinde gelirse
  domain oradan alınır, gelmezse `FileTransferSettings:TargetDomain` kullanılır.
