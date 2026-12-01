using System.Data.Common;
using System.Runtime.CompilerServices;
using CnGalWebSite.DataModel.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace CnGalWebSite.APIServer.Application.AiContent;

internal sealed class AiContentCacheInvalidation(AiContentCache cache) : SaveChangesInterceptor
{
    private static readonly object Changed = new();
    private readonly ConditionalWeakTable<DbContext, object> _changedContexts = new();
    private readonly ConditionalWeakTable<DbTransaction, object> _changedTransactions = new();

    public IInterceptor CreateCommitInterceptor() => new CommitInterceptor(this);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        var context = eventData.Context;
        if (context is null) return result;

        _changedContexts.Remove(context);
        if (context.ChangeTracker.Entries().Any(entry => entry.State switch
        {
            EntityState.Added or EntityState.Deleted =>
                entry.Entity is AiTagRule or Tag or Entry || entry.Metadata.Name == "EntryTag",
            EntityState.Modified => entry.Entity switch
            {
                AiTagRule => true,
                Tag => entry.Property("ParentCodeNavigationId").IsModified,
                Entry => entry.Property(nameof(Entry.Type)).IsModified,
                _ => false,
            },
            _ => false,
        }))
            _changedContexts.Add(context, Changed);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SavingChanges(eventData, result));

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        var context = eventData.Context;
        if (context is null || !_changedContexts.Remove(context) || result == 0) return result;

        if (context.Database.CurrentTransaction is { } transaction)
            _changedTransactions.AddOrUpdate(transaction.GetDbTransaction(), Changed);
        else
            cache.Invalidate();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SavedChanges(eventData, result));

    private void TransactionCommitted(DbTransaction transaction)
    {
        if (_changedTransactions.Remove(transaction)) cache.Invalidate();
    }

    private sealed class CommitInterceptor(AiContentCacheInvalidation invalidation) : DbTransactionInterceptor
    {
        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
            => invalidation.TransactionCommitted(transaction);

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            invalidation.TransactionCommitted(transaction);
            return Task.CompletedTask;
        }
    }
}
