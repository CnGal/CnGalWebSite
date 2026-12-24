using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.TimedTask.Infrastructure;

namespace CnGalWebSite.TimedTask.DataReositories
{
    public class RepositoryBase<Tentity, TPrimaryKey>
        : EfRepositoryBase<AppDbContext, Tentity, TPrimaryKey>, IRepository<Tentity, TPrimaryKey>
        where Tentity : class
    {
        public RepositoryBase(AppDbContext dbContext) : base(dbContext)
        {
        }
    }
}
