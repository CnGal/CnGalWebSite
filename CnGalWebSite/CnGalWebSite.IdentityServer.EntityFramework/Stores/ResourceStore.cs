// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IdentityServer4.EntityFramework.Interfaces;
using IdentityServer4.EntityFramework.Mappers;
using IdentityServer4.Models;
using IdentityServer4.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityServer4.EntityFramework.Stores
{
    public class ResourceStore : IResourceStore
    {
        protected readonly IConfigurationDbContext Context;
        protected readonly ILogger<ResourceStore> Logger;

        public ResourceStore(IConfigurationDbContext context, ILogger<ResourceStore> logger)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
            Logger = logger;
        }

        public virtual async Task<IEnumerable<ApiResource>> FindApiResourcesByNameAsync(IEnumerable<string> apiResourceNames)
        {
            if (apiResourceNames == null)
            {
                throw new ArgumentNullException(nameof(apiResourceNames));
            }

            var names = apiResourceNames.ToArray();
            if (names.Length == 0)
            {
                return Enumerable.Empty<ApiResource>();
            }

            var apis = await Context.ApiResources
                .AsNoTracking()
                .AsSplitQuery()
                .Where(x => names.Contains(x.Name))
                .Include(x => x.Secrets)
                .Include(x => x.Scopes)
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var models = apis.Select(x => x.ToModel()).ToArray();

            if (models.Any())
            {
                Logger.LogDebug("Found {apis} API resource in database", models.Select(x => x.Name));
            }
            else
            {
                Logger.LogDebug("Did not find {apis} API resource in database", apiResourceNames);
            }

            return models;
        }

        public virtual async Task<IEnumerable<ApiResource>> FindApiResourcesByScopeNameAsync(IEnumerable<string> scopeNames)
        {
            if (scopeNames == null)
            {
                throw new ArgumentNullException(nameof(scopeNames));
            }

            var names = scopeNames.ToArray();
            if (names.Length == 0)
            {
                return Enumerable.Empty<ApiResource>();
            }

            var apis = await Context.ApiResources
                .AsNoTracking()
                .AsSplitQuery()
                .Where(x => x.Scopes.Any(s => names.Contains(s.Scope)))
                .Include(x => x.Secrets)
                .Include(x => x.Scopes)
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var models = apis.Select(x => x.ToModel()).ToArray();

            Logger.LogDebug("Found {apis} API resources in database", models.Select(x => x.Name));

            return models;
        }

        public virtual async Task<IEnumerable<IdentityResource>> FindIdentityResourcesByScopeNameAsync(IEnumerable<string> scopeNames)
        {
            if (scopeNames == null)
            {
                throw new ArgumentNullException(nameof(scopeNames));
            }

            var scopes = scopeNames.ToArray();
            if (scopes.Length == 0)
            {
                return Enumerable.Empty<IdentityResource>();
            }

            var results = await Context.IdentityResources
                .AsNoTracking()
                .AsSplitQuery()
                .Where(x => scopes.Contains(x.Name))
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var models = results.Select(x => x.ToModel()).ToArray();

            Logger.LogDebug("Found {scopes} identity scopes in database", models.Select(x => x.Name));

            return models;
        }

        public virtual async Task<IEnumerable<ApiScope>> FindApiScopesByNameAsync(IEnumerable<string> scopeNames)
        {
            if (scopeNames == null)
            {
                throw new ArgumentNullException(nameof(scopeNames));
            }

            var scopes = scopeNames.ToArray();
            if (scopes.Length == 0)
            {
                return Enumerable.Empty<ApiScope>();
            }

            var results = await Context.ApiScopes
                .AsNoTracking()
                .AsSplitQuery()
                .Where(x => scopes.Contains(x.Name))
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var models = results.Select(x => x.ToModel()).ToArray();

            Logger.LogDebug("Found {scopes} scopes in database", models.Select(x => x.Name));

            return models;
        }

        public virtual async Task<Resources> GetAllResourcesAsync()
        {
            var identity = await Context.IdentityResources
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var apis = await Context.ApiResources
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.Secrets)
                .Include(x => x.Scopes)
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var scopes = await Context.ApiScopes
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.UserClaims)
                .Include(x => x.Properties)
                .ToArrayAsync();

            var result = new Resources(
                identity.Select(x => x.ToModel()),
                apis.Select(x => x.ToModel()),
                scopes.Select(x => x.ToModel()));

            Logger.LogDebug(
                "Found {scopes} as all scopes, and {apis} as API resources",
                result.IdentityResources.Select(x => x.Name).Union(result.ApiScopes.Select(x => x.Name)),
                result.ApiResources.Select(x => x.Name));

            return result;
        }
    }
}
