using CnGalWebSite.Backend.Common.EntityFramework;
using CnGalWebSite.DrawingBed.Infrastructure;

namespace CnGalWebSite.DrawingBed.DataReositories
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
