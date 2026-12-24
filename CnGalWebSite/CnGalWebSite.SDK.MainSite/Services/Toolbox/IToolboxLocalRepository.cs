namespace CnGalWebSite.SDK.MainSite.Services.Toolbox;

public interface IToolboxLocalRepository<TEntity>
    where TEntity : class
{
    Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<TEntity> InsertAsync(TEntity entity, CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default);
}

public sealed class ToolboxStorageException(string message, Exception innerException)
    : IOException(message, innerException);
