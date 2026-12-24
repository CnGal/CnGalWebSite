// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;

namespace IdentityServer4.EntityFramework.Entities
{
    public class IdentityResource
    {
        public int Id { get; set; }

        public bool Enabled { get; set; } = true;

        public string Name { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        public bool Required { get; set; }

        public bool Emphasize { get; set; }

        public bool ShowInDiscoveryDocument { get; set; } = true;

        public List<IdentityResourceClaim> UserClaims { get; set; }

        public List<IdentityResourceProperty> Properties { get; set; }

        public DateTime Created { get; set; } = DateTime.UtcNow;

        public DateTime? Updated { get; set; }

        public bool NonEditable { get; set; }
    }

    public class IdentityResourceClaim : UserClaim
    {
        public int IdentityResourceId { get; set; }

        public IdentityResource IdentityResource { get; set; }
    }

    public class IdentityResourceProperty : Property
    {
        public int IdentityResourceId { get; set; }

        public IdentityResource IdentityResource { get; set; }
    }
}
