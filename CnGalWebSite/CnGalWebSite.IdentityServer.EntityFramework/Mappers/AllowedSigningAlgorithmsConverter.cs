// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;

namespace IdentityServer4.EntityFramework.Mappers
{
    public static class AllowedSigningAlgorithmsConverter
    {
        public static string Convert(ICollection<string> sourceMember)
        {
            if (sourceMember == null || !sourceMember.Any())
            {
                return null;
            }

            return string.Join(",", sourceMember.Distinct());
        }

        public static ICollection<string> Convert(string sourceMember)
        {
            var list = new HashSet<string>();
            if (!string.IsNullOrWhiteSpace(sourceMember))
            {
                sourceMember = sourceMember.Trim();
                foreach (var item in sourceMember.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Distinct())
                {
                    list.Add(item);
                }
            }

            return list;
        }
    }
}
