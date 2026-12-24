using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Services.Messages
{
    public interface IViewRenderService
    {
        string Render(string viewPath);
        string Render<Model>(string viewPath, Model model);
        Task<string> RenderAsync(string viewPath);
        Task<string> RenderAsync<Model>(string viewPath, Model model);
    }
}
