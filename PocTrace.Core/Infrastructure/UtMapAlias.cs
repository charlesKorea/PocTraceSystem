using System;
using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// x2_m 행이 없으면 x2 의 UT 매핑을 쓴다. x2_m 행이 있으면 그 행만 쓴다.
    /// </summary>
    public static class UtMapAlias
    {
        public static void CopyX2WhenX2mMissing(
            Dictionary<string, Dictionary<string, Dictionary<string, string>>> map)
        {
            if (map == null)
                return;
            Dictionary<string, Dictionary<string, string>> own;
            if (map.TryGetValue(Data.DdwLine.CacheKey, out own) && own != null && own.Count > 0)
                return;
            Dictionary<string, Dictionary<string, string>> x2;
            if (!map.TryGetValue("x2", out x2) || x2 == null)
                return;
            map[Data.DdwLine.CacheKey] = x2;
        }

        public static Dictionary<string, Dictionary<string, string>> Resolve(
            Dictionary<string, Dictionary<string, Dictionary<string, string>>> maps,
            string dbName)
        {
            var empty = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (maps == null || string.IsNullOrWhiteSpace(dbName))
                return empty;
            Dictionary<string, Dictionary<string, string>> map;
            if (maps.TryGetValue(dbName, out map) && map != null && map.Count > 0)
                return map;
            if (Data.DdwLine.IsCacheKey(dbName) && maps.TryGetValue("x2", out map) && map != null)
                return map;
            return map ?? empty;
        }

        /// <summary>
        /// TB_UTILITY_COMPATIBLE 이름 쌍 → UT→호환 UT 집합. 양방향.
        /// </summary>
        public static Dictionary<string, HashSet<string>> BuildCompatibleNames(
            IEnumerable<UtilityCompatiblePair> pairs)
        {
            var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            if (pairs == null)
                return map;
            foreach (var pair in pairs)
            {
                if (pair == null)
                    continue;
                string a = (pair.UtilityNameA ?? string.Empty).Trim();
                string b = (pair.UtilityNameB ?? string.Empty).Trim();
                if (a.Length == 0 || b.Length == 0)
                    continue;
                if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                    continue;
                AddCompatEdge(map, a, b);
                AddCompatEdge(map, b, a);
            }
            return map;
        }

        public static bool CompatibleNamesMatch(
            string left,
            string right,
            IReadOnlyDictionary<string, HashSet<string>> compatible)
        {
            string a = (left ?? string.Empty).Trim();
            string b = (right ?? string.Empty).Trim();
            if (a.Length == 0 || b.Length == 0 || compatible == null || compatible.Count == 0)
                return false;
            HashSet<string> set;
            return compatible.TryGetValue(a, out set) && set != null && set.Contains(b);
        }

        private static void AddCompatEdge(
            Dictionary<string, HashSet<string>> map,
            string from,
            string to)
        {
            HashSet<string> set;
            if (!map.TryGetValue(from, out set) || set == null)
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                map[from] = set;
            }
            set.Add(to);
        }
    }
}
