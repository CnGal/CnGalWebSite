// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;

namespace IdentityServer4.EntityFramework.Mappers
{
    public static class ApiResourceMappers
    {
        public static Models.ApiResource ToModel(this Entities.ApiResource entity)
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

            return new Models.ApiResource
            {
                Enabled = entity.Enabled,
                Name = entity.Name,
                DisplayName = entity.DisplayName,
                Description = entity.Description,
                ShowInDiscoveryDocument = entity.ShowInDiscoveryDocument,
                AllowedAccessTokenSigningAlgorithms = AllowedSigningAlgorithmsConverter.Convert(entity.AllowedAccessTokenSigningAlgorithms),
                ApiSecrets = entity.Secrets?.Select(x => new Models.Secret
                {
                    Description = x.Description,
                    Value = x.Value,
                    Expiration = SpecifyUtc(x.Expiration),
                    Type = x.Type
                }).ToList() ?? new List<Models.Secret>(),
                Scopes = entity.Scopes?.Select(x => x.Scope).ToList() ?? new List<string>(),
                UserClaims = entity.UserClaims?.Select(x => x.Type).ToList() ?? new List<string>(),
                Properties = properties
            };
        }

        public static Entities.ApiResource ToEntity(this Models.ApiResource model)
        {
            if (model == null)
            {
                return null;
            }

            return new Entities.ApiResource
            {
                Enabled = model.Enabled,
                Name = model.Name,
                DisplayName = model.DisplayName,
                Description = model.Description,
                ShowInDiscoveryDocument = model.ShowInDiscoveryDocument,
                AllowedAccessTokenSigningAlgorithms = AllowedSigningAlgorithmsConverter.Convert(model.AllowedAccessTokenSigningAlgorithms),
                Secrets = model.ApiSecrets?.Select(x => new Entities.ApiResourceSecret
                {
                    Description = x.Description,
                    Value = x.Value,
                    Expiration = x.Expiration,
                    Type = x.Type
                }).ToList() ?? new List<Entities.ApiResourceSecret>(),
                Scopes = model.Scopes?.Select(x => new Entities.ApiResourceScope
                {
                    Scope = x
                }).ToList() ?? new List<Entities.ApiResourceScope>(),
                UserClaims = model.UserClaims?.Select(x => new Entities.ApiResourceClaim
                {
                    Type = x
                }).ToList() ?? new List<Entities.ApiResourceClaim>(),
                Properties = model.Properties?.Select(x => new Entities.ApiResourceProperty
                {
                    Key = x.Key,
                    Value = x.Value
                }).ToList() ?? new List<Entities.ApiResourceProperty>()
            };
        }

        private static DateTime? SpecifyUtc(DateTime? value)
        {
            if (!value.HasValue)
            {
                return null;
            }

            return value.Value.Kind == DateTimeKind.Utc
                ? value.Value
                : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
        }
    }
}
