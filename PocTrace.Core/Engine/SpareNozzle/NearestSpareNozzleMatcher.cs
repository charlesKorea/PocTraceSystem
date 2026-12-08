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
            if (report.Tiles.Count > 0)
            {
                report.MinTx = report.Tiles.Min(t => t.Tx);
                report.MaxTx = report.Tiles.Max(t => t.Tx);
                report.MinTy = report.Tiles.Min(t => t.Ty);
                report.MaxTy = report.Tiles.Max(t => t.Ty);
                report.MaxNozzleCount = report.Tiles.Max(t => t.NozzleCount);
                report.MaxCapacitySizeSum = report.Tiles.Max(t => t.CapacitySizeSum);
            }
            return report;
        }

        public SpareEquipmentPreview Preview(SpareNozzleMatchRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var preview = new SpareEquipmentPreview
            {
                DbName = _cache.DbName,
                InputKey = request.Key,
                LookupKind = request.LookupKind.ToString()
            };
            if (string.IsNullOrWhiteSpace(request.Key))
            {
                preview.Warnings.Add("EMPTY_KEY");
                return preview;
            }

            var equipment = ResolveEquipment(request);
            preview.EquipmentCount = equipment.Count;
            if (equipment.Count == 0)
            {
                preview.Warnings.Add("EQUIPMENT_NOT_FOUND");
                return preview;
            }

            // Sub1에 main 포함 설비를 앞으로. 없으면 전체(sub 포함 대상 포함).
            var ordered = equipment
                .OrderByDescending(e => SpareNozzleRules.IsMainSub1(e.Sub1Name))
                .ThenBy(e => e.Tag ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                var eq = ordered[i];
                var item = new SpareEquipmentPreviewItem
                {
                    EquipmentId = eq.InstanceId,
                    NumericId = eq.InstanceNumericId,
                    Tag = eq.Tag,
                    Name = eq.Name,
                    ConstructionCode = eq.ConstructionCode,
                    Sub1Name = eq.Sub1Name,
                    PosX = eq.PosX,
                    PosY = eq.PosY,
                    PosZ = eq.PosZ,
                    IsMainSub1 = SpareNozzleRules.IsMainSub1(eq.Sub1Name)
                };
                var pocs = _cache.GetPocsByOwner(eq.InstanceId)
                    .Where(p => p != null)
                    .OrderBy(p => p.ConnectionOrder ?? int.MaxValue)
                    .ThenBy(p => p.InstanceId)
                    .ToList();
                for (int p = 0; p < pocs.Count; p++)
                {
                    var poc = pocs[p];
                    item.Pocs.Add(new SparePocPreview
                    {
                        PocId = poc.InstanceId,
                        PocName = poc.PocName,
                        UtilityName = poc.UtilityName,
                        UtilityGroupName = poc.UtilityGroupName,
                        Size = poc.Size,
                        PosX = poc.PosX,
                        PosY = poc.PosY,
                        PosZ = poc.PosZ,
                        ExcludedUtGroup = SpareNozzleRules.IsExcludedUtGroup(poc.UtilityGroupName)
                    });
                }
                item.DefaultPoc = item.Pocs.FirstOrDefault(x => !x.ExcludedUtGroup && SpareNozzleRules.HasValidCoords(new PocData
                {
                    PosX = x.PosX,
                    PosY = x.PosY,
                    PosZ = x.PosZ
                })) ?? item.Pocs.FirstOrDefault();
                preview.Equipment.Add(item);
            }
            return preview;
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

            var row = BaseEquipRow(eq, poc, request);
            row.Status = SpareMatchStatus.Matched;
            row.StatusText = "Matched";
            row.StatusTextKo = SpareNozzleRules.StatusKo(SpareMatchStatus.Matched);
            row.EquipX = ex;
            row.EquipY = ey;
            row.EquipZ = ez;
            row.NozzleNodeId = cand.Owner.InstanceId;
            row.NozzleNumericId = cand.Owner.InstanceNumericId;
            row.NozzleTag = cand.Owner.Tag;
            row.NozzleName = cand.Owner.Name;
            row.NozzlePocId = cand.Poc.InstanceId;
            row.NozzleConnTag = cand.Poc.ReferenceTag;
            row.NozzleSize = cand.Poc.Size;
            row.NozzleX = cand.Poc.PosX;
            row.NozzleY = cand.Poc.PosY;
            row.NozzleZ = cand.Poc.PosZ;
            row.DistanceMm = dist;
            row.DistanceM = dist / 1000.0;
            row.Score = score;
            row.SlaExceeded = sla;
            row.CapacitySlots = slots;
            row.CapacityUsedAfter = usedAfter;
            return row;
        }

        private static SpareNozzleMatchRow SkipEquipmentRow(NodeInfo eq, string reason)
        {
            var row = BaseEquipRow(eq, null, null);
            row.Status = SpareMatchStatus.Skipped;
            row.StatusText = "Skipped";
            row.StatusTextKo = SpareNozzleRules.StatusKo(SpareMatchStatus.Skipped);
            row.ExcludeReason = reason;
            row.ExcludeReasonKo = SpareNozzleRules.ReasonKo(reason);
            row.GrayExcluded = true;
            return row;
        }

        private static SpareNozzleMatchRow SkipPocRow(
            NodeInfo eq, PocData poc, SpareNozzleMatchRequest request, string reason, bool gray)
        {
            var row = BaseEquipRow(eq, poc, request);
            row.Status = SpareMatchStatus.Skipped;
            row.StatusText = "Skipped";
            row.StatusTextKo = SpareNozzleRules.StatusKo(SpareMatchStatus.Skipped);
            row.ExcludeReason = reason;
            row.ExcludeReasonKo = SpareNozzleRules.ReasonKo(reason);
            row.GrayExcluded = gray;
            return row;
        }

        private static SpareNozzleMatchRow UnmatchedEquipmentRow(NodeInfo eq, string reason)
        {
            var row = BaseEquipRow(eq, null, null);
            row.Status = SpareMatchStatus.Unmatched;
            row.StatusText = "Unmatched";
            row.StatusTextKo = SpareNozzleRules.StatusKo(SpareMatchStatus.Unmatched);
            row.ExcludeReason = reason;
            row.ExcludeReasonKo = SpareNozzleRules.ReasonKo(reason);
            return row;
        }

        private static SpareNozzleMatchRow UnmatchedPocRow(
            NodeInfo eq, PocData poc, SpareNozzleMatchRequest request, string reason)
        {
            var row = BaseEquipRow(eq, poc, request);
            row.Status = SpareMatchStatus.Unmatched;
            row.StatusText = "Unmatched";
            row.StatusTextKo = SpareNozzleRules.StatusKo(SpareMatchStatus.Unmatched);
            row.ExcludeReason = reason;
            row.ExcludeReasonKo = SpareNozzleRules.ReasonKo(reason);
            return row;
        }

        private static SpareNozzleMatchRow BaseEquipRow(NodeInfo eq, PocData poc, SpareNozzleMatchRequest request)
        {
            var row = new SpareNozzleMatchRow
            {
                EquipmentId = eq.InstanceId,
                EquipmentNumericId = eq.InstanceNumericId,
                EquipmentTag = eq.Tag,
                EquipmentName = eq.Name,
                ConstructionCode = eq.ConstructionCode,
                Sub1Name = eq.Sub1Name,
                EquipNodeX = eq.PosX,
                EquipNodeY = eq.PosY,
                EquipNodeZ = eq.PosZ
            };
            if (poc != null)
            {
                double ox = request != null ? request.OffsetX : 0;
                double oy = request != null ? request.OffsetY : 0;
                double oz = request != null ? request.OffsetZ : 0;
                row.EquipPocId = poc.InstanceId;
                row.EquipPocName = poc.PocName;
                row.UtilityName = poc.UtilityName;
                row.UtilityGroupName = poc.UtilityGroupName;
                row.EquipSize = poc.Size;
                row.EquipX = poc.PosX + ox;
                row.EquipY = poc.PosY + oy;
                row.EquipZ = poc.PosZ + oz;
            }
            return row;
        }

        private sealed class SpareCandidate
        {
            public PocData Poc;
            public NodeInfo Owner;
        }
    }
}
