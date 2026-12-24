using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace CnGalWebSite.Backend.Common.EntityFramework
{
    /// <summary>
    /// 后端服务统一的基础 EF Core 仓储实现，消除多个微服务间重复粘贴的 CRUD/查询/计数代码。
    /// </summary>
    public class EfRepositoryBase<TDbContext, TEntity, TPrimaryKey>
        where TDbContext : DbContext
        where TEntity : class
    {
        protected readonly TDbContext _dbContext;

        public virtual DbSet<TEntity> Table => _dbContext.Set<TEntity>();

        public EfRepositoryBase(TDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public IQueryable<TEntity> GetAll() => Table.AsQueryable();

        public List<TEntity> GetAllList() => GetAll().ToList();

        public Task<List<TEntity>> GetAllListAsync() => GetAll().ToListAsync();

        public List<TEntity> GetAllList(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).ToList();

        public Task<List<TEntity>> GetAllListAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).ToListAsync();

        public TEntity Single(Expression<Func<TEntity, bool>> predicate) => GetAll().Single(predicate);

        public Task<TEntity> SingleAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().SingleAsync(predicate);

        public TEntity? FirstOrDefault(Expression<Func<TEntity, bool>> predicate) => GetAll().FirstOrDefault(predicate);

        public Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().FirstOrDefaultAsync(predicate);

        public TEntity Insert(TEntity entity)
        {
            var newEntity = Table.Add(entity).Entity;
            Save();
            return newEntity;
        }

        public async Task<TEntity> InsertAsync(TEntity entity)
        {
            var entry = await Table.AddAsync(entity);
            await SaveAsync();
            return entry.Entity;
        }

        public virtual TEntity Update(TEntity entity)
        {
            AttachIfNot(entity);
            _dbContext.Entry(entity).State = EntityState.Modified;
            Save();
            return entity;
        }

        public virtual async Task<TEntity> UpdateAsync(TEntity entity)
        {
            AttachIfNot(entity);
            _dbContext.Entry(entity).State = EntityState.Modified;
            await SaveAsync();
            return entity;
        }

        public void Delete(TEntity entity)
        {
            AttachIfNot(entity);
            Table.Remove(entity);
            Save();
        }

        public async Task DeleteAsync(TEntity entity)
        {
            AttachIfNot(entity);
            Table.Remove(entity);
            await SaveAsync();
        }

        public void Delete(Expression<Func<TEntity, bool>> predicate)
        {
            var entities = GetAll().Where(predicate).ToList();
            if (entities.Count == 0)
            {
                return;
            }

            Table.RemoveRange(entities);
            Save();
        }

        public async Task DeleteAsync(Expression<Func<TEntity, bool>> predicate)
        {
            var entities = await GetAll().Where(predicate).ToListAsync();
            if (entities.Count == 0)
            {
                return;
            }

            Table.RemoveRange(entities);
            await SaveAsync();
        }

        public int Count() => GetAll().Count();

        public Task<int> CountAsync() => GetAll().CountAsync();

        public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().AnyAsync(predicate);

        public int Count(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).Count();

        public Task<int> CountAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).CountAsync();

        public long LongCount() => GetAll().LongCount();

        public Task<long> LongCountAsync() => GetAll().LongCountAsync();

        public long LongCount(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).LongCount();

        public Task<long> LongCountAsync(Expression<Func<TEntity, bool>> predicate) => GetAll().Where(predicate).LongCountAsync();

        public virtual void Clear()
        {
            _dbContext.ChangeTracker.Clear();
        }

        protected virtual void AttachIfNot(TEntity entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var entry = _dbContext.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                entry.State = EntityState.Unchanged;
            }
        }

        protected void Save()
        {
            _dbContext.SaveChanges();
        }

        protected Task SaveAsync()
        {
            return _dbContext.SaveChangesAsync();
        }
    }
}
