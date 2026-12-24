// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;

namespace IdentityServer4.EntityFramework.Entities
{
    public class ApiResource
    {
        public int Id { get; set; }

        public bool Enabled { get; set; } = true;

        public string Name { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        public string AllowedAccessTokenSigningAlgorithms { get; set; }

        public bool ShowInDiscoveryDocument { get; set; } = true;

        public List<ApiResourceSecret> Secrets { get; set; }

        public List<ApiResourceScope> Scopes { get; set; }

        public List<ApiResourceClaim> UserClaims { get; set; }

        public List<ApiResourceProperty> Properties { get; set; }

        public DateTime Created { get; set; } = DateTime.UtcNow;

        public DateTime? Updated { get; set; }

        public DateTime? LastAccessed { get; set; }

        public bool NonEditable { get; set; }
    }

    public class ApiResourceClaim : UserClaim
    {
        public int ApiResourceId { get; set; }

        public ApiResource ApiResource { get; set; }
    }

    public class ApiResourceProperty : Property
    {
        public int ApiResourceId { get; set; }

        public ApiResource ApiResource { get; set; }
    }

    public class ApiResourceScope
    {
        public int Id { get; set; }

        public string Scope { get; set; }

        public int ApiResourceId { get; set; }

        public ApiResource ApiResource { get; set; }
    }

    public class ApiResourceSecret : Secret
    {
        public int ApiResourceId { get; set; }

        public ApiResource ApiResource { get; set; }
    }
}
