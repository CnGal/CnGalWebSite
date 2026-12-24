using System.Threading.Tasks;

namespace CnGalWebSite.ProjectSite.API.Services.Notices
{
    public interface INoticeService
    {
        Task PutNoticeAsync(string notice);
    }
}
