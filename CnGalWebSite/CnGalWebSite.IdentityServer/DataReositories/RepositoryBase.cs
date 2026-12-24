using CnGalWebSite.Backend.Common.EntityFramework;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.DataReositories
{
    public class RepositoryBase<TDbContext, Tentity, TPrimaryKey>
        : EfRepositoryBase<TDbContext, Tentity, TPrimaryKey>, IRepository<TDbContext, Tentity, TPrimaryKey>
        where Tentity : class
        where TDbContext : DbContext
    {
        public RepositoryBase(TDbContext dbContext) : base(dbContext)
        {
        }
    }
}
