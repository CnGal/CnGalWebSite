using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.Services.Core
{
    public interface ILive2DService
    {
        event Action Live2DInitialized;

        Task<bool> TryInitAsync();

        Task SetModelAsync(int index);

        Task SetExpression(string name);

        Task CleanExpression();

        Task SetClothes(string name);


        Task SetStockings(string name);


        Task SetShoes(string name);


        Task SetMotion(string group, int index);

        Task CleanMotion();

        Task ReleaseLive2DAsync();

        Task StartKanbanImageGeneration();

        Task<string> GetKanbanImageGeneration();

        event Action<string> KanbanImageGenerated;
    }
}
