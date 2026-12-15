using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 2: 검색 시드와 같은 Tag 또는 같은 건설코드의 설비 그룹(부모만).
    /// NearestSpareNozzleMatcher.Preview를 시드로 재사용한다.
    /// </summary>
    public sealed class EquipmentDiscoveryService
    {
        private readonly IGraphCache _cache;

        public EquipmentDiscoveryService(IGraphCache cache)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
        }

        public List<NodeInfo> ResolveGroup(UtilityWorkbenchRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var seedReq = new SpareNozzleMatchRequest
            {
                LookupKind = request.LookupKind,
                Key = request.Key,
                IncludePartialTagMatch = request.IncludePartialTagMatch
            };
            var matcher = new NearestSpareNozzleMatcher(_cache);
            var preview = matcher.Preview(seedReq);
            var seeds = new List<NodeInfo>();
            foreach (var item in preview.Equipment)
            {
                NodeInfo n;
                if (_cache.TryGetNode(item.EquipmentId, out n) && n != null)
                    seeds.Add(n);
            }
            if (seeds.Count == 0)
                return seeds;

            var tags = new HashSet<string>(
                seeds.Select(s => (s.Tag ?? "").Trim()).Where(t => t.Length > 0),
                StringComparer.OrdinalIgnoreCase);
            var codes = new HashSet<string>(
                seeds.Select(s => (s.ConstructionCode ?? "").Trim()).Where(c => c.Length > 0),
                StringComparer.OrdinalIgnoreCase);

            var all = new Dictionary<Guid, NodeInfo>();
            foreach (var n in _cache.EnumerateNodes())
            {
                if (n == null || n.Type != NodeType.Equipment || n.ParentInstanceId != Guid.Empty)
                    continue;
                string tag = (n.Tag ?? "").Trim();
                string code = (n.ConstructionCode ?? "").Trim();
                bool hit = (tag.Length > 0 && tags.Contains(tag))
                    || (code.Length > 0 && codes.Contains(code));
                if (!hit) continue;
                if (SpareNozzleRules.EquipmentExcludeReason(n) != null)
                    continue;
                all[n.InstanceId] = n;
            }
            foreach (var s in seeds)
            {
                if (s.ParentInstanceId == Guid.Empty)
                    all[s.InstanceId] = s;
            }
            return all.Values
                .OrderBy(n => n.Tag ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n.InstanceId)
                .ToList();
        }
    }
}
