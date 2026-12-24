using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;

namespace CnGalWebSite.Backend.Common.EntityFramework
{
    public static class MySqlDbContextExtensions
    {
        public static DbContextOptionsBuilder UseCnGalMySql(
            this DbContextOptionsBuilder optionsBuilder,
            string connectionString,
            bool useSplitQuery = true,
            string? migrationsAssembly = null)
        {
            return optionsBuilder.UseMySql(
                connectionString,
                ServerVersion.AutoDetect(connectionString),
                mysqlOptions =>
                {
                    if (useSplitQuery)
                    {
                        mysqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                    }

                    if (!string.IsNullOrWhiteSpace(migrationsAssembly))
                    {
                        mysqlOptions.MigrationsAssembly(migrationsAssembly);
                    }

                    mysqlOptions.UseParameterizedCollectionMode(ParameterTranslationMode.Constant);
                });
        }
    }

    /// <summary>
    /// 主站数据库历史存储为东八区时间，读写时与 UTC 互转（±8 小时）。
    /// </summary>
    public sealed class EFCoreChinaOffsetUtcValueConverter : ValueConverter<DateTime, DateTime>
    {
        public EFCoreChinaOffsetUtcValueConverter()
            : base(
                v => v.AddHours(8),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc).AddHours(v == DateTime.MinValue ? 0 : -8))
        {
        }
    }

    public sealed class EFCoreChinaOffsetUtcNullableValueConverter : ValueConverter<DateTime?, DateTime?>
    {
        public EFCoreChinaOffsetUtcNullableValueConverter()
            : base(
                v => v == null ? null : v.Value.AddHours(8),
                v => v == null ? null : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc).AddHours(v.Value == DateTime.MinValue ? 0 : -8))
        {
        }
    }

    /// <summary>
    /// 数据库直接存储 UTC 时间，仅在读取时显式标记 DateTimeKind.Utc。
    /// </summary>
    public sealed class EFCoreUtcKindValueConverter : ValueConverter<DateTime, DateTime>
    {
        public EFCoreUtcKindValueConverter()
            : base(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    public sealed class EFCoreUtcKindNullableValueConverter : ValueConverter<DateTime?, DateTime?>
    {
        public EFCoreUtcKindNullableValueConverter()
            : base(
                v => v == null ? null : v.Value,
                v => v == null ? null : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc))
        {
        }
    }
}
