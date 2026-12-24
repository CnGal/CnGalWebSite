// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;
using IdentityServer4.Models;

namespace IdentityServer4.EntityFramework.Mappers
{
    public static class ClientMappers
    {
        public static Models.Client ToModel(this Entities.Client entity)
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

            return new Models.Client
            {
                Enabled = entity.Enabled,
                ClientId = entity.ClientId,
                ProtocolType = entity.ProtocolType,
                ClientSecrets = entity.ClientSecrets?.Select(x => new Models.Secret
                {
                    Description = x.Description,
                    Value = x.Value,
                    Expiration = SpecifyUtc(x.Expiration),
                    Type = x.Type
                }).ToList() ?? new List<Models.Secret>(),
                RequireClientSecret = entity.RequireClientSecret,
                ClientName = entity.ClientName,
                Description = entity.Description,
                ClientUri = entity.ClientUri,
                LogoUri = entity.LogoUri,
                RequireConsent = entity.RequireConsent,
                AllowRememberConsent = entity.AllowRememberConsent,
                AlwaysIncludeUserClaimsInIdToken = entity.AlwaysIncludeUserClaimsInIdToken,
                AllowedGrantTypes = entity.AllowedGrantTypes?.Select(x => x.GrantType).ToList() ?? new List<string>(),
                RequirePkce = entity.RequirePkce,
                AllowPlainTextPkce = entity.AllowPlainTextPkce,
                RequireRequestObject = entity.RequireRequestObject,
                AllowAccessTokensViaBrowser = entity.AllowAccessTokensViaBrowser,
                RedirectUris = entity.RedirectUris?.Select(x => x.RedirectUri).ToList() ?? new List<string>(),
                PostLogoutRedirectUris = entity.PostLogoutRedirectUris?.Select(x => x.PostLogoutRedirectUri).ToList() ?? new List<string>(),
                FrontChannelLogoutUri = entity.FrontChannelLogoutUri,
                FrontChannelLogoutSessionRequired = entity.FrontChannelLogoutSessionRequired,
                BackChannelLogoutUri = entity.BackChannelLogoutUri,
                BackChannelLogoutSessionRequired = entity.BackChannelLogoutSessionRequired,
                AllowOfflineAccess = entity.AllowOfflineAccess,
                AllowedScopes = entity.AllowedScopes?.Select(x => x.Scope).ToList() ?? new List<string>(),
                IdentityTokenLifetime = entity.IdentityTokenLifetime,
                AllowedIdentityTokenSigningAlgorithms = AllowedSigningAlgorithmsConverter.Convert(entity.AllowedIdentityTokenSigningAlgorithms),
                AccessTokenLifetime = entity.AccessTokenLifetime,
                AuthorizationCodeLifetime = entity.AuthorizationCodeLifetime,
                ConsentLifetime = entity.ConsentLifetime,
                AbsoluteRefreshTokenLifetime = entity.AbsoluteRefreshTokenLifetime,
                SlidingRefreshTokenLifetime = entity.SlidingRefreshTokenLifetime,
                RefreshTokenUsage = (TokenUsage)entity.RefreshTokenUsage,
                UpdateAccessTokenClaimsOnRefresh = entity.UpdateAccessTokenClaimsOnRefresh,
                RefreshTokenExpiration = (TokenExpiration)entity.RefreshTokenExpiration,
                AccessTokenType = (AccessTokenType)entity.AccessTokenType,
                EnableLocalLogin = entity.EnableLocalLogin,
                IdentityProviderRestrictions = entity.IdentityProviderRestrictions?.Select(x => x.Provider).ToList() ?? new List<string>(),
                IncludeJwtId = entity.IncludeJwtId,
                Claims = entity.Claims?.Select(x => new Models.ClientClaim(x.Type, x.Value)).ToList() ?? new List<Models.ClientClaim>(),
                AlwaysSendClientClaims = entity.AlwaysSendClientClaims,
                ClientClaimsPrefix = entity.ClientClaimsPrefix,
                PairWiseSubjectSalt = entity.PairWiseSubjectSalt,
                AllowedCorsOrigins = entity.AllowedCorsOrigins?.Select(x => x.Origin).ToList() ?? new List<string>(),
                Properties = properties,
                UserSsoLifetime = entity.UserSsoLifetime,
                UserCodeType = entity.UserCodeType,
                DeviceCodeLifetime = entity.DeviceCodeLifetime
            };
        }

        public static Entities.Client ToEntity(this Models.Client model)
        {
            if (model == null)
            {
                return null;
            }

            return new Entities.Client
            {
                Enabled = model.Enabled,
                ClientId = model.ClientId,
                ProtocolType = model.ProtocolType,
                ClientSecrets = model.ClientSecrets?.Select(x => new Entities.ClientSecret
                {
                    Description = x.Description,
                    Value = x.Value,
                    Expiration = x.Expiration,
                    Type = x.Type
                }).ToList() ?? new List<Entities.ClientSecret>(),
                RequireClientSecret = model.RequireClientSecret,
                ClientName = model.ClientName,
                Description = model.Description,
                ClientUri = model.ClientUri,
                LogoUri = model.LogoUri,
                RequireConsent = model.RequireConsent,
                AllowRememberConsent = model.AllowRememberConsent,
                AlwaysIncludeUserClaimsInIdToken = model.AlwaysIncludeUserClaimsInIdToken,
                AllowedGrantTypes = model.AllowedGrantTypes?.Select(x => new Entities.ClientGrantType
                {
                    GrantType = x
                }).ToList() ?? new List<Entities.ClientGrantType>(),
                RequirePkce = model.RequirePkce,
                AllowPlainTextPkce = model.AllowPlainTextPkce,
                RequireRequestObject = model.RequireRequestObject,
                AllowAccessTokensViaBrowser = model.AllowAccessTokensViaBrowser,
                RedirectUris = model.RedirectUris?.Select(x => new Entities.ClientRedirectUri
                {
                    RedirectUri = x
                }).ToList() ?? new List<Entities.ClientRedirectUri>(),
                PostLogoutRedirectUris = model.PostLogoutRedirectUris?.Select(x => new Entities.ClientPostLogoutRedirectUri
                {
                    PostLogoutRedirectUri = x
                }).ToList() ?? new List<Entities.ClientPostLogoutRedirectUri>(),
                FrontChannelLogoutUri = model.FrontChannelLogoutUri,
                FrontChannelLogoutSessionRequired = model.FrontChannelLogoutSessionRequired,
                BackChannelLogoutUri = model.BackChannelLogoutUri,
                BackChannelLogoutSessionRequired = model.BackChannelLogoutSessionRequired,
                AllowOfflineAccess = model.AllowOfflineAccess,
                AllowedScopes = model.AllowedScopes?.Select(x => new Entities.ClientScope
                {
                    Scope = x
                }).ToList() ?? new List<Entities.ClientScope>(),
                IdentityTokenLifetime = model.IdentityTokenLifetime,
                AllowedIdentityTokenSigningAlgorithms = AllowedSigningAlgorithmsConverter.Convert(model.AllowedIdentityTokenSigningAlgorithms),
                AccessTokenLifetime = model.AccessTokenLifetime,
                AuthorizationCodeLifetime = model.AuthorizationCodeLifetime,
                ConsentLifetime = model.ConsentLifetime,
                AbsoluteRefreshTokenLifetime = model.AbsoluteRefreshTokenLifetime,
                SlidingRefreshTokenLifetime = model.SlidingRefreshTokenLifetime,
                RefreshTokenUsage = (int)model.RefreshTokenUsage,
                UpdateAccessTokenClaimsOnRefresh = model.UpdateAccessTokenClaimsOnRefresh,
                RefreshTokenExpiration = (int)model.RefreshTokenExpiration,
                AccessTokenType = (int)model.AccessTokenType,
                EnableLocalLogin = model.EnableLocalLogin,
                IdentityProviderRestrictions = model.IdentityProviderRestrictions?.Select(x => new Entities.ClientIdPRestriction
                {
                    Provider = x
                }).ToList() ?? new List<Entities.ClientIdPRestriction>(),
                IncludeJwtId = model.IncludeJwtId,
                Claims = model.Claims?.Select(x => new Entities.ClientClaim
                {
                    Type = x.Type,
                    Value = x.Value
                }).ToList() ?? new List<Entities.ClientClaim>(),
                AlwaysSendClientClaims = model.AlwaysSendClientClaims,
                ClientClaimsPrefix = model.ClientClaimsPrefix,
                PairWiseSubjectSalt = model.PairWiseSubjectSalt,
                AllowedCorsOrigins = model.AllowedCorsOrigins?.Select(x => new Entities.ClientCorsOrigin
                {
                    Origin = x
                }).ToList() ?? new List<Entities.ClientCorsOrigin>(),
                Properties = model.Properties?.Select(x => new Entities.ClientProperty
                {
                    Key = x.Key,
                    Value = x.Value
                }).ToList() ?? new List<Entities.ClientProperty>(),
                UserSsoLifetime = model.UserSsoLifetime,
                UserCodeType = model.UserCodeType,
                DeviceCodeLifetime = model.DeviceCodeLifetime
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
