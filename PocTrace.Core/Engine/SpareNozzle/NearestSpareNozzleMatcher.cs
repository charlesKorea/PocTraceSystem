using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public sealed class NearestSpareNozzleMatcher
    {
        private readonly IGraphCache _cache;

        public NearestSpareNozzleMatcher(IGraphCache cache)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
        }

        public SpareNozzleMatchReport Run(SpareNozzleMatchRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var report = new SpareNozzleMatchReport
            {
                DbName = _cache.DbName,
                InputKey = request.Key,
                LookupKind = request.LookupKind.ToString(),
                OffsetX = request.OffsetX,
                OffsetY = request.OffsetY,
                OffsetZ = request.OffsetZ,
                RadiusMm = request.RadiusMm > 0 ? request.RadiusMm : SpareNozzleRules.DefaultRadiusMm
            };

            if (string.IsNullOrWhiteSpace(request.Key))
            {
                report.Warnings.Add("EMPTY_KEY");
                return report;
            }

            var equipment = ResolveEquipment(request);
            report.EquipmentCount = equipment.Count;
            if (equipment.Count == 0)
            {
                report.Warnings.Add("EQUIPMENT_NOT_FOUND");
                return report;
            }

            var utMap = SpareNozzleRules.ResolveUtMap(_cache);
            var candidates = BuildCandidates();
            var capacityUsed = new Dictionary<Guid, int>();

            foreach (var eq in equipment)
            {
                if (!SpareNozzleRules.IsNozzleTargetEquipment(eq))
                {
                    string reason = SpareNozzleRules.IsDeleteConstruction(eq.ConstructionCode)
                        ? "DeleteConstruction"
                        : "Sub1NotMainOrSub";
                    report.Rows.Add(SkipEquipmentRow(eq, reason));
                    report.SkippedCount++;
                    continue;
                }

                var pocs = _cache.GetPocsByOwner(eq.InstanceId)
                    .Where(p => p != null)
                    .OrderBy(p => p.ConnectionOrder ?? int.MaxValue)
                    .ThenBy(p => p.InstanceId)
                    .ToList();

                if (pocs.Count == 0)
                {
                    report.Rows.Add(UnmatchedEquipmentRow(eq, "NoPocs"));
                    report.UnmatchedCount++;
                    continue;
                }

                foreach (var poc in pocs)
                {
                    if (SpareNozzleRules.IsExcludedUtGroup(poc.UtilityGroupName))
                    {
                        report.Rows.Add(SkipPocRow(eq, poc, request, "ExcludedUtGroup", gray: true));
                        report.SkippedCount++;
                        continue;
                    }

                    double ex = poc.PosX + request.OffsetX;
                    double ey = poc.PosY + request.OffsetY;
                    double ez = poc.PosZ + request.OffsetZ;
                    if (!SpareNozzleRules.HasValidCoords(poc) && request.OffsetX == 0 && request.OffsetY == 0 && request.OffsetZ == 0)
                    {
                        report.Rows.Add(UnmatchedPocRow(eq, poc, request, "InvalidCoords"));
                        report.UnmatchedCount++;
                        continue;
                    }

                    var ranked = new List<Tuple<double, SpareCandidate>>();

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        var c = candidates[i];
                        if (!SpareNozzleRules.UtNamesMatch(poc.UtilityName, c.Poc.UtilityName, utMap))
                            continue;
                        double dist = SpareNozzleRules.Distance3D(ex, ey, ez, c.Poc.PosX, c.Poc.PosY, c.Poc.PosZ);
                        if (dist > report.RadiusMm)
                            continue;
                        ranked.Add(Tuple.Create(dist, c));
                    }

                    ranked.Sort((a, b) =>
                    {
                        int cmp = a.Item1.CompareTo(b.Item1);
                        if (cmp != 0)
                            return cmp;
                        return a.Item2.Poc.InstanceId.CompareTo(b.Item2.Poc.InstanceId);
                    });

                    SpareNozzleMatchRow row = null;
                    for (int r = 0; r < ranked.Count; r++)
                    {
                        var cand = ranked[r].Item2;
                        double dist = ranked[r].Item1;
                        int slots = SpareNozzleRules.SizeCapacity(cand.Poc.Size, poc.Size);
                        if (slots <= 0)
                            continue;
                        int used;
                        capacityUsed.TryGetValue(cand.Poc.InstanceId, out used);
                        if (used >= slots)
                            continue;

                        capacityUsed[cand.Poc.InstanceId] = used + 1;
                        row = MatchedRow(eq, poc, request, cand, dist, slots, used + 1);
                        break;
                    }

                    if (row == null)
                    {
                        report.Rows.Add(UnmatchedPocRow(eq, poc, request, ranked.Count == 0 ? "NoCandidateInRadius" : "CapacityExhausted"));
                        report.UnmatchedCount++;
                    }
                    else
                    {
                        report.Rows.Add(row);
                        report.MatchedCount++;
                        if (row.SlaExceeded)
                            report.SlaExceededCount++;
                    }
                }
            }

            return report;
        }

        public SpareHeatmapReport BuildHeatmap(double tileMm, string utilityFilter)
        {
            double tile = tileMm > 0 ? tileMm : SpareNozzleRules.DefaultTileMm;
            var report = new SpareHeatmapReport
            {
                DbName = _cache.DbName,
                TileMm = tile
            };

            string filter = string.IsNullOrWhiteSpace(utilityFilter) ? null : utilityFilter.Trim();
            var tileMap = new Dictionary<string, SpareHeatmapTile>(StringComparer.OrdinalIgnoreCase);
            var utMap = new Dictionary<string, SpareHeatmapUtSummary>(StringComparer.OrdinalIgnoreCase);

            foreach (var poc in EnumerateEmptyNozzlePocs())
            {
                if (filter != null
                    && !string.Equals((poc.UtilityName ?? string.Empty).Trim(), filter, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!SpareNozzleRules.HasValidCoords(poc))
                    continue;

                report.EmptyNozzlePocCount++;
                int tx = (int)Math.Floor(poc.PosX / tile);
                int ty = (int)Math.Floor(poc.PosY / tile);
                string ut = string.IsNullOrWhiteSpace(poc.UtilityName) ? "(empty)" : poc.UtilityName.Trim();
                string key = tx + "|" + ty + "|" + ut.ToUpperInvariant();

                SpareHeatmapTile cell;
                if (!tileMap.TryGetValue(key, out cell))
                {
                    cell = new SpareHeatmapTile
                    {
                        Tx = tx,
                        Ty = ty,
                        CenterX = (tx + 0.5) * tile,
                        CenterY = (ty + 0.5) * tile,
                        UtilityName = ut
                    };
                    tileMap[key] = cell;
                }
                cell.NozzleCount++;
                cell.CapacitySizeSum += poc.Size > 0 ? poc.Size : 1;

                SpareHeatmapUtSummary sum;
                if (!utMap.TryGetValue(ut, out sum))
                {
                    sum = new SpareHeatmapUtSummary { UtilityName = ut };
                    utMap[ut] = sum;
                }
                sum.NozzleCount++;
                sum.CapacitySizeSum += poc.Size > 0 ? poc.Size : 1;
            }

            report.Tiles = tileMap.Values
                .OrderByDescending(t => t.NozzleCount)
                .ThenBy(t => t.UtilityName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            report.TileCount = report.Tiles.Count;
            report.ByUtility = utMap.Values
                .OrderByDescending(u => u.NozzleCount)
                .ThenBy(u => u.UtilityName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return report;
        }

        private List<NodeInfo> ResolveEquipment(SpareNozzleMatchRequest request)
        {
            string key = request.Key.Trim();
            if (request.LookupKind == SpareLookupKind.ConstructionCode)
            {
                return _cache.EnumerateNodes()
                    .Where(n => n != null
                        && n.Type == NodeType.Equipment
                        && !string.IsNullOrWhiteSpace(n.ConstructionCode)
                        && string.Equals(n.ConstructionCode.Trim(), key, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(n => n.Tag ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n.InstanceId)
                    .ToList();
            }

            return _cache.FindNodesByTag(key, request.IncludePartialTagMatch)
                .Where(n => n != null && n.Type == NodeType.Equipment)
                .OrderBy(n => n.Tag ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n.InstanceId)
                .ToList();
        }

        private List<SpareCandidate> BuildCandidates()
        {
            var list = new List<SpareCandidate>();
            foreach (var poc in EnumerateEmptyNozzlePocs())
            {
                if (!SpareNozzleRules.HasValidCoords(poc))
                    continue;
                NodeInfo owner;
                if (!_cache.TryGetNode(poc.OwnerId, out owner) || owner == null)
                    continue;
                list.Add(new SpareCandidate { Poc = poc, Owner = owner });
            }
            return list;
        }

        private IEnumerable<PocData> EnumerateEmptyNozzlePocs()
        {
            foreach (var poc in _cache.EnumeratePocs())
            {
                if (poc == null)
                    continue;
                NodeType type = _cache.GetNodeType(poc.OwnerId);
                if (SpareNozzleRules.IsEmptyNozzlePoc(poc, type))
                    yield return poc;
            }
        }

        private static SpareNozzleMatchRow MatchedRow(
            NodeInfo eq,
            PocData poc,
            SpareNozzleMatchRequest request,
            SpareCandidate cand,
            double dist,
            int slots,
            int usedAfter)
        {
            double ex = poc.PosX + request.OffsetX;
            double ey = poc.PosY + request.OffsetY;
            double ez = poc.PosZ + request.OffsetZ;
            int score = SpareNozzleRules.ConnectionScore(
                dist, cand.Poc.Size, poc.Size, cand.Poc.PosZ - ez);
            // SLA 기준은 고정 50 m. 검색 반경을 키운 경우에만 Matched이면서 초과 가능.
            bool sla = dist > SpareNozzleRules.DefaultRadiusMm + 1e-6;

            return new SpareNozzleMatchRow
            {
                Status = SpareMatchStatus.Matched,
                StatusText = "Matched",
                EquipmentId = eq.InstanceId,
                EquipmentTag = eq.Tag,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name,
                EquipPocId = poc.InstanceId,
                EquipPocName = poc.PocName,
                UtilityName = poc.UtilityName,
                UtilityGroupName = poc.UtilityGroupName,
                EquipSize = poc.Size,
                EquipX = ex,
                EquipY = ey,
                EquipZ = ez,
                NozzleNodeId = cand.Owner.InstanceId,
                NozzleTag = cand.Owner.Tag,
                NozzleName = cand.Owner.Name,
                NozzlePocId = cand.Poc.InstanceId,
                NozzleConnTag = cand.Poc.ReferenceTag,
                NozzleSize = cand.Poc.Size,
                NozzleX = cand.Poc.PosX,
                NozzleY = cand.Poc.PosY,
                NozzleZ = cand.Poc.PosZ,
                DistanceMm = dist,
                DistanceM = dist / 1000.0,
                Score = score,
                SlaExceeded = sla,
                CapacitySlots = slots,
                CapacityUsedAfter = usedAfter
            };
        }

        private static SpareNozzleMatchRow SkipEquipmentRow(NodeInfo eq, string reason)
        {
            return new SpareNozzleMatchRow
            {
                Status = SpareMatchStatus.Skipped,
                StatusText = "Skipped",
                ExcludeReason = reason,
                EquipmentId = eq.InstanceId,
                EquipmentTag = eq.Tag,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name,
                GrayExcluded = true
            };
        }

        private static SpareNozzleMatchRow SkipPocRow(
            NodeInfo eq, PocData poc, SpareNozzleMatchRequest request, string reason, bool gray)
        {
            return new SpareNozzleMatchRow
            {
                Status = SpareMatchStatus.Skipped,
                StatusText = "Skipped",
                ExcludeReason = reason,
                GrayExcluded = gray,
                EquipmentId = eq.InstanceId,
                EquipmentTag = eq.Tag,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name,
                EquipPocId = poc.InstanceId,
                EquipPocName = poc.PocName,
                UtilityName = poc.UtilityName,
                UtilityGroupName = poc.UtilityGroupName,
                EquipSize = poc.Size,
                EquipX = poc.PosX + request.OffsetX,
                EquipY = poc.PosY + request.OffsetY,
                EquipZ = poc.PosZ + request.OffsetZ
            };
        }

        private static SpareNozzleMatchRow UnmatchedEquipmentRow(NodeInfo eq, string reason)
        {
            return new SpareNozzleMatchRow
            {
                Status = SpareMatchStatus.Unmatched,
                StatusText = "Unmatched",
                ExcludeReason = reason,
                EquipmentId = eq.InstanceId,
                EquipmentTag = eq.Tag,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name
            };
        }

        private static SpareNozzleMatchRow UnmatchedPocRow(
            NodeInfo eq, PocData poc, SpareNozzleMatchRequest request, string reason)
        {
            return new SpareNozzleMatchRow
            {
                Status = SpareMatchStatus.Unmatched,
                StatusText = "Unmatched",
                ExcludeReason = reason,
                EquipmentId = eq.InstanceId,
                EquipmentTag = eq.Tag,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name,
                EquipPocId = poc.InstanceId,
                EquipPocName = poc.PocName,
                UtilityName = poc.UtilityName,
                UtilityGroupName = poc.UtilityGroupName,
                EquipSize = poc.Size,
                EquipX = poc.PosX + request.OffsetX,
                EquipY = poc.PosY + request.OffsetY,
                EquipZ = poc.PosZ + request.OffsetZ
            };
        }

        private sealed class SpareCandidate
        {
            public PocData Poc;
            public NodeInfo Owner;
        }
    }
}
