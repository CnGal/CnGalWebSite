using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Reflection;

namespace CnGalWebSite.Core.Extensions
{
    public static class ServiceCollectionConventionExtensions
    {
        /// <summary>
        /// 按约定扫描程序集内的公开非泛型实现类并按其公开接口注册，替代第三方 NetCore.AutoRegisterDi。
        /// </summary>
        public static IServiceCollection AddServicesByConvention(
            this IServiceCollection services,
            Assembly assembly,
            Func<Type, bool> predicate,
            ServiceLifetime lifetime = ServiceLifetime.Scoped)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(assembly);
            ArgumentNullException.ThrowIfNull(predicate);

            var implementationTypes = assembly.GetExportedTypes()
                .Where(t => t.IsClass && !t.IsAbstract && !t.IsGenericType && !t.IsNested && predicate(t));

            foreach (var implType in implementationTypes)
            {
                var interfaces = implType.GetInterfaces()
                    .Where(i => i.IsPublic && i != typeof(IDisposable) && i != typeof(IAsyncDisposable));

                foreach (var iface in interfaces)
                {
                    services.Add(new ServiceDescriptor(iface, implType, lifetime));
                }
            }

            return services;
        }
    }
}
