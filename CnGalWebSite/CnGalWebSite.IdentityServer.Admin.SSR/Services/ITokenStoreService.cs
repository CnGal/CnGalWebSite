using CnGalWebSite.IdentityServer.Admin.SSR.Models;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Services
{
    public interface ITokenStoreService
    {
        Task<AppUserAccessToken> GetAsync(string id, CancellationToken cancellationToken = default);

        Task SetAsync(AppUserAccessToken model, CancellationToken cancellationToken = default);

        Task DeleteAsync(string id, CancellationToken cancellationToken = default);
    }
}
