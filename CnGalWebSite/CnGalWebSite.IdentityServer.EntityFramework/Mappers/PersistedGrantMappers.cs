// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;

namespace IdentityServer4.EntityFramework.Mappers
{
    public static class PersistedGrantMappers
    {
        public static Models.PersistedGrant ToModel(this Entities.PersistedGrant entity)
        {
            if (entity == null)
            {
                return null;
            }

            return new Models.PersistedGrant
            {
                Key = entity.Key,
                Type = entity.Type,
                SubjectId = entity.SubjectId,
                SessionId = entity.SessionId,
                ClientId = entity.ClientId,
                Description = entity.Description,
                CreationTime = SpecifyUtc(entity.CreationTime),
                Expiration = SpecifyUtc(entity.Expiration),
                ConsumedTime = SpecifyUtc(entity.ConsumedTime),
                Data = entity.Data
            };
        }

        public static Entities.PersistedGrant ToEntity(this Models.PersistedGrant model)
        {
            if (model == null)
            {
                return null;
            }

            return new Entities.PersistedGrant
            {
                Key = model.Key,
                Type = model.Type,
                SubjectId = model.SubjectId,
                SessionId = model.SessionId,
                ClientId = model.ClientId,
                Description = model.Description,
                CreationTime = model.CreationTime,
                Expiration = model.Expiration,
                ConsumedTime = model.ConsumedTime,
                Data = model.Data
            };
        }

        public static void UpdateEntity(this Models.PersistedGrant model, Entities.PersistedGrant entity)
        {
            if (model == null || entity == null)
            {
                return;
            }

            entity.Key = model.Key;
            entity.Type = model.Type;
            entity.SubjectId = model.SubjectId;
            entity.SessionId = model.SessionId;
            entity.ClientId = model.ClientId;
            entity.Description = model.Description;
            entity.CreationTime = model.CreationTime;
            entity.Expiration = model.Expiration;
            entity.ConsumedTime = model.ConsumedTime;
            entity.Data = model.Data;
        }

        private static DateTime SpecifyUtc(DateTime value)
        {
            return value.Kind == DateTimeKind.Utc
                ? value
                : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        private static DateTime? SpecifyUtc(DateTime? value)
        {
            return value.HasValue ? SpecifyUtc(value.Value) : (DateTime?)null;
        }
    }
}
