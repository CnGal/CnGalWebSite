using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace CnGalWebSite.Extensions
{
    public static class ListExtension
    {
        public static List<T> Random<T>(this List<T> sources)
        {
            if (sources == null || sources.Count <= 1)
            {
                return sources;
            }

            System.Random.Shared.Shuffle(CollectionsMarshal.AsSpan(sources));
            return sources;
        }

        /// <summary>
        /// string 的 列表 清理相同项目
        /// </summary>
        /// <param name="informations"></param>
        /// <returns></returns>
        public static List<string> Purge(this List<string> informations)
        {
            if (informations == null || informations.Count <= 1)
            {
                return informations;
            }

            var distinct = informations.Distinct().ToList();
            if (distinct.Count != informations.Count)
            {
                informations.Clear();
                informations.AddRange(distinct);
            }

            return informations;
        }
    }
}
