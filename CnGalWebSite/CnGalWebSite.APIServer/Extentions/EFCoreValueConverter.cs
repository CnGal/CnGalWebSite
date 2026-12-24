using CnGalWebSite.Backend.Common.EntityFramework;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;

namespace CnGalWebSite.APIServer.Extentions
{
    internal sealed class EFCoreUtcValueConverter : ValueConverter<DateTime, DateTime>
    {
        private static readonly EFCoreChinaOffsetUtcValueConverter Inner = new();

        public EFCoreUtcValueConverter()
            : base(Inner.ConvertToProviderExpression, Inner.ConvertFromProviderExpression)
        {
        }
    }

    internal sealed class EFCoreUtcNullableValueConverter : ValueConverter<DateTime?, DateTime?>
    {
        private static readonly EFCoreChinaOffsetUtcNullableValueConverter Inner = new();

        public EFCoreUtcNullableValueConverter()
            : base(Inner.ConvertToProviderExpression, Inner.ConvertFromProviderExpression)
        {
        }
    }
}
