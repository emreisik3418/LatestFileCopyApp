@echo off
rem ------------------------------------------------------------------
rem  Sbox (HsmService) WCF istemci siniflarini WSDLden uretir (.NET 8).
rem  Cikti: Sbox\HsmServiceProxy.cs  (namespace LatestFileCopyApp.Sbox)
rem
rem  Kurulum (bir kez): dotnet tool install --global dotnet-svcutil
rem  Kullanim:  generate-sbox-proxy.bat <WSDL adresi veya dosya yolu>
rem  Ornek:     generate-sbox-proxy.bat "https://SBOX-SUNUCU/SboxWcfHost/HSMService.svc?wsdl"
rem ------------------------------------------------------------------
setlocal

if "%~1"=="" (
  echo Kullanim: %~nx0 ^<WSDL adresi veya dosya yolu^>
  exit /b 2
)

where dotnet-svcutil >nul 2>nul
if errorlevel 1 (
  echo [HATA] dotnet-svcutil bulunamadi. Kurulum: dotnet tool install --global dotnet-svcutil
  echo        Alternatif: Visual Studio - Add - Service Reference - WCF Web Service
  exit /b 1
)

pushd "%~dp0.."
dotnet-svcutil "%~1" --namespace "*,LatestFileCopyApp.Sbox" --outputDir Sbox --outputFile HsmServiceProxy.cs
set "RC=%ERRORLEVEL%"
popd

if not "%RC%"=="0" (
  echo [HATA] Proxy uretilemedi.
  exit /b 1
)

echo [OK] Uretildi: Sbox\HsmServiceProxy.cs
exit /b 0
