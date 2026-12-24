// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Collections.Generic;

namespace IdentityServer4.EntityFramework.Entities
{
    public class ApiScope
    {
        public int Id { get; set; }

        public bool Enabled { get; set; } = true;

        public string Name { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        public bool Required { get; set; }

        public bool Emphasize { get; set; }

        public bool ShowInDiscoveryDocument { get; set; } = true;

        public List<ApiScopeClaim> UserClaims { get; set; }

        public List<ApiScopeProperty> Properties { get; set; }
    }

    public class ApiScopeClaim : UserClaim
    {
        public int ScopeId { get; set; }

        public ApiScope Scope { get; set; }
    }

    public class ApiScopeProperty : Property
    {
        public int ScopeId { get; set; }

        public ApiScope Scope { get; set; }
    }
}
