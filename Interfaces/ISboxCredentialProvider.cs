using System.Threading;
using System.Threading.Tasks;
using LatestFileCopyApp.Models;

namespace LatestFileCopyApp.Interfaces
{
    public interface ISboxCredentialProvider
    {
        /// <summary>
        /// Sbox'tan kimlik bilgisini alır. Sbox kapalıysa (IsEnabled=false) null döner.
        /// Sbox açık ama kimlik alınamazsa SboxCredentialException fırlatır.
        /// </summary>
        Task<Credential?> GetCredentialsAsync(CancellationToken cancellationToken = default);
    }
}
