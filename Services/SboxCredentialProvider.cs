using System;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using LatestFileCopyApp.Interfaces;
using LatestFileCopyApp.Models;
using LatestFileCopyApp.Sbox;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LatestFileCopyApp.Services
{
    public sealed class SboxCredentialException : Exception
    {
        public SboxCredentialException(string message, Exception? inner = null, bool isTransient = false)
            : base(message, inner)
        {
            IsTransient = isTransient;
        }

        /// <summary>true: ağ/servis hatası, tekrar denenebilir. false: kayıt yok, format hatası vb.</summary>
        public bool IsTransient { get; }
    }

    /// <summary>
    /// Kimlik bilgisini Sbox (HsmService, WCF) servisinden alır.
    /// LatestFileCopyApp.Sbox namespace'indeki proxy sınıfları (HsmServiceClient vb.) WSDL'den üretilir,
    /// bkz. Sbox\README.md.
    /// </summary>
    public sealed class SboxCredentialProvider : ISboxCredentialProvider
    {
        private const int MaxMessageSize = 10 * 1024 * 1024;

        private readonly IOptionsMonitor<SboxSettings> _settings;
        private readonly ILogger<SboxCredentialProvider> _logger;

        public SboxCredentialProvider(IOptionsMonitor<SboxSettings> settings, ILogger<SboxCredentialProvider> logger)
        {
            _settings = settings;
            _logger = logger;
        }

        public async Task<Credential?> GetCredentialsAsync(CancellationToken cancellationToken = default)
        {
            var s = _settings.CurrentValue;

            if (!s.IsEnabled)
            {
                _logger.LogInformation("Sbox is disabled. Target credentials from FileTransferSettings will be used.");
                return null;
            }

            Validate(s);

            int maxAttempts = Math.Max(1, s.MaxAttempts);
            for (int attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var credential = await FetchAsync(s);
                    _logger.LogInformation("Sbox credential received for {Target} (user: {Username}).", s, credential.Username);
                    return credential;
                }
                catch (SboxCredentialException ex) when (ex.IsTransient && attempt < maxAttempts)
                {
                    _logger.LogWarning("Sbox call failed for {Target} (attempt {Attempt}/{Max}): {Error}. Retrying in {Delay}s...",
                        s, attempt, maxAttempts, ex.InnerException?.Message ?? ex.Message, s.RetryDelaySeconds);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, s.RetryDelaySeconds)), cancellationToken);
                }
            }
        }

        private static async Task<Credential> FetchAsync(SboxSettings s)
        {
            var timeout = TimeSpan.FromSeconds(Math.Max(1, s.TimeoutSeconds));
            var securityMode = s.ServiceUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase)
                ? BasicHttpSecurityMode.Transport
                : BasicHttpSecurityMode.None;

            var binding = new BasicHttpBinding(securityMode)
            {
                OpenTimeout = timeout,
                SendTimeout = timeout,
                ReceiveTimeout = timeout,
                CloseTimeout = timeout,
                MaxReceivedMessageSize = MaxMessageSize
            };

            var client = new HsmServiceClient(binding, new EndpointAddress(s.ServiceUrl));

            OpSysSensDataListDVO response;
            try
            {
                var request = new OpSysSensDataNameRequest
                {
                    AppName = s.AppName,
                    SubAppName = s.SubAppName,
                    SensitiveDataName = s.SensitiveDataName,
                    OperationRequest = new OpRequestDVO
                    {
                        ClientIP = s.ClientIp,
                        ServerIP = string.IsNullOrWhiteSpace(s.ServerIp) ? s.ClientIp : s.ServerIp,
                        KullName = s.Username,
                        KullPass = s.Password
                    }
                };

                response = await client.GetParametersWithNameAsync(request);
                client.Close();
            }
            catch (Exception ex)
            {
                client.Abort(); // hatalı WCF kanalı Close ile değil Abort ile kapatılır
                throw new SboxCredentialException($"Sbox call failed: {s}", ex, isTransient: true);
            }

            if (response == null)
                throw new SboxCredentialException($"Sbox returned an empty response: {s}");

            if (response.OperationResult != null && !string.IsNullOrEmpty(response.OperationResult.UserMsg))
                throw new SboxCredentialException($"Sbox returned an error ({s}): {response.OperationResult.UserMsg}");

            if (response.SensDataList != null)
            {
                foreach (var sd in response.SensDataList)
                {
                    if (sd != null && s.SensitiveDataName == sd.MBL_SENSDATA_NAME)
                        return Parse(sd.MBL_SENSDATA_ENCRYPTED_VALUE, s);
                }
            }

            throw new SboxCredentialException($"Sbox record not found: {s}");
        }

        /// <summary>Beklenen format "kullanici;sifre". Şifrede ';' varsa korunur.</summary>
        internal static Credential Parse(string? value, SboxSettings s)
        {
            int idx = value == null ? -1 : value.IndexOf(';');
            if (value == null || idx <= 0 || idx == value.Length - 1)
                throw new SboxCredentialException($"Sbox value is not in 'username;password' format: {s}");

            return new Credential(value[..idx], value[(idx + 1)..]);
        }

        private static void Validate(SboxSettings s)
        {
            string? missing =
                string.IsNullOrWhiteSpace(s.ServiceUrl) ? nameof(s.ServiceUrl) :
                string.IsNullOrWhiteSpace(s.Username) ? nameof(s.Username) :
                string.IsNullOrWhiteSpace(s.Password) ? nameof(s.Password) :
                string.IsNullOrWhiteSpace(s.AppName) ? nameof(s.AppName) :
                string.IsNullOrWhiteSpace(s.SubAppName) ? nameof(s.SubAppName) :
                string.IsNullOrWhiteSpace(s.SensitiveDataName) ? nameof(s.SensitiveDataName) :
                string.IsNullOrWhiteSpace(s.ClientIp) ? nameof(s.ClientIp) :
                null;

            if (missing != null)
                throw new SboxCredentialException($"SboxSettings:{missing} is not configured in appsettings.json.");
        }
    }
}
