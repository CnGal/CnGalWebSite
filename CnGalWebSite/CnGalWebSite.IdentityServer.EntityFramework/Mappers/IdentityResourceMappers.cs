// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Collections.Generic;
using System.Linq;

namespace IdentityServer4.EntityFramework.Mappers
{
    public static class IdentityResourceMappers
    {
        public static Models.IdentityResource ToModel(this Entities.IdentityResource entity)
        {
            if (entity == null)
            {
                return null;
            }

            var properties = new Dictionary<string, string>();
            if (entity.Properties != null)
            {
                foreach (var item in entity.Properties)
                {
                    properties[item.Key] = item.Value;
                }
            }

            return new Models.IdentityResource
            {
                Enabled = entity.Enabled,
                Name = entity.Name,
                DisplayName = entity.DisplayName,
                Description = entity.Description,
                Required = entity.Required,
                Emphasize = entity.Emphasize,
                ShowInDiscoveryDocument = entity.ShowInDiscoveryDocument,
                UserClaims = entity.UserClaims?.Select(x => x.Type).ToList() ?? new List<string>(),
                Properties = properties
            };
        }

        public static Entities.IdentityResource ToEntity(this Models.IdentityResource model)
        {
            if (model == null)
            {
                return null;
            }

            return new Entities.IdentityResource
            {
                Enabled = model.Enabled,
                Name = model.Name,
                DisplayName = model.DisplayName,
                Description = model.Description,
                Required = model.Required,
                Emphasize = model.Emphasize,
                ShowInDiscoveryDocument = model.ShowInDiscoveryDocument,
                UserClaims = model.UserClaims?.Select(x => new Entities.IdentityResourceClaim
                {
                    Type = x
                }).ToList() ?? new List<Entities.IdentityResourceClaim>(),
                Properties = model.Properties?.Select(x => new Entities.IdentityResourceProperty
                {
                    Key = x.Key,
                    Value = x.Value
                }).ToList() ?? new List<Entities.IdentityResourceProperty>()
            };
        }
    }
}
