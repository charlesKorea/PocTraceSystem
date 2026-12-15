using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;
using Serilog;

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
                RadiusMm = SpareNozzleRules.ClampRadiusMm(request.RadiusMm),
                Spaces = _cache.Spaces == null ? new List<SpaceZone>() : _cache.Spaces.ToList()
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
                string eqSkip = SpareNozzleRules.EquipmentExcludeReason(eq);
                if (eqSkip != null)
                {
                    report.Rows.Add(SkipEquipmentRow(eq, eqSkip));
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
                    report.Rows.Add(SkipEquipmentRow(eq, "NoPocs"));
                    report.SkippedCount++;
                    continue;
                }

                foreach (var poc in pocs)
                {
                    string pocSkip = SpareNozzleRules.MatchingExcludeReason(poc);
                    if (pocSkip != null)
                    {
                        // 제외 행은 KPI·「제외」필터용으로 Rows에 넣음. Excel/기본 표는 프론트·ReportView에서 걸러짐.
                        report.Rows.Add(SkipPocRow(eq, poc, request, pocSkip, true));
                        report.SkippedCount++;
                        continue;
                    }

                    double ex = poc.PosX + request.OffsetX;
                    double ey = poc.PosY + request.OffsetY;
                    double ez = poc.PosZ + request.OffsetZ;

                    var ranked = new List<Tuple<double, SpareCandidate, bool>>();

                    for (int i = 0; i < candidates.Count; i++)
                    {
                        var c = candidates[i];
                        if (!SpareNozzleRules.UtNamesMatch(
                                poc.UtilityName, c.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                            continue;
                        bool bdi = SpareNozzleRules.IsBdiConstructionMatch(
                            eq.ConstructionCode, c.Poc.BimDesignInfo);
                        double dist = SpareNozzleRules.Distance3D(ex, ey, ez, c.Poc.PosX, c.Poc.PosY, c.Poc.PosZ);
                        // BDI(POC BIM_DESIGN_INFO 건설코드 일치)는 거리 제한 없음.
                        if (!bdi && dist > report.RadiusMm)
                            continue;
                        ranked.Add(Tuple.Create(dist, c, bdi));
                    }

                    ranked.Sort((a, b) =>
                    {
                        // BDI 우선, 그다음 거리. 같은 노즐 중복 사용은 capacityUsed로 차단.
                        if (a.Item3 != b.Item3)
                            return a.Item3 ? -1 : 1;
                        int cmp = a.Item1.CompareTo(b.Item1);
                        if (cmp != 0)
                            return cmp;
                        return a.Item2.Poc.InstanceId.CompareTo(b.Item2.Poc.InstanceId);
                    });

                    SpareNozzleMatchRow row = null;
                    SpareCandidate matchedCand = null;
                    double matchedDist = 0;
                    bool matchedBdi = false;
                    for (int r = 0; r < ranked.Count; r++)
                    {
                        var cand = ranked[r].Item2;
                        double dist = ranked[r].Item1;
                        bool bdi = ranked[r].Item3;
                        int slots = SpareNozzleRules.SizeCapacity(cand.Poc.Size, poc.Size);
                        if (slots <= 0)
                            continue;
                        int used;
                        capacityUsed.TryGetValue(cand.Poc.InstanceId, out used);
                        // Size로 불가(slots=0) 제외. 노즐 POC는 1회만 매핑(중복 방지).
                        if (used >= 1)
                            continue;

                        capacityUsed[cand.Poc.InstanceId] = used + 1;
                        matchedCand = cand;
                        matchedDist = dist;
                        matchedBdi = bdi;
                        row = MatchedRow(eq, poc, request, cand, dist, slots, used + 1, bdi);
                        break;
                    }

                    if (row == null)
                    {
                        string reason = ranked.Count == 0 ? "NoCandidateInRadius" : "CapacityExhausted";
                        var unmatched = UnmatchedPocRow(eq, poc, request, reason);
                        FillUnmatchedUtMapping(unmatched, poc, utMap);
                        Log.Information(
                            "[SpareMatch] Unmatched eqp={EqpTag} equipPocId={PocId} ut={Ut} utId={UtId} mapped={Mapped} mappedIds={MappedIds} reason={Reason}",
                            unmatched.EquipmentTag,
                            unmatched.EquipPocId,
                            unmatched.UtilityName,
                            unmatched.UtilityId == Guid.Empty ? "" : unmatched.UtilityId.ToString("D"),
                            unmatched.MappedUtilityNames,
                            unmatched.MappedUtilityIds,
                            reason);
                        report.Rows.Add(unmatched);
                        report.UnmatchedCount++;
                    }
                    else
                    {
                        ApplyFlowCheck(row, poc, matchedCand);
                        if (matchedBdi && matchedCand != null)
                            FillBetterAlternative(row, ranked, matchedCand, matchedDist, capacityUsed, poc);
                        report.Rows.Add(row);
                        report.MatchedCount++;
                        if (row.SlaExceeded)
                            report.SlaExceededCount++;
                        if (row.FlowNg)
                            report.FlowNgCount++;
                        if (row.BetterAltAvailable)
                            report.BetterAltCount++;
                    }
                }
            }

            return report;
        }

        public SpareHeatmapReport BuildHeatmap(double tileMm, string utilityFilter, string utilityGroupFilter)
        {
            double tile = tileMm > 0 ? tileMm : SpareNozzleRules.DefaultTileMm;
            var report = new SpareHeatmapReport
            {
                DbName = _cache.DbName,
                TileMm = tile
            };

            string ugFilter = string.IsNullOrWhiteSpace(utilityGroupFilter) ? null : utilityGroupFilter.Trim();
            string utFilter = string.IsNullOrWhiteSpace(utilityFilter) ? null : utilityFilter.Trim();
            var tileMap = new Dictionary<string, SpareHeatmapTile>(StringComparer.OrdinalIgnoreCase);
            var utMap = new Dictionary<string, SpareHeatmapUtSummary>(StringComparer.OrdinalIgnoreCase);
            var ugMap = new Dictionary<string, SpareHeatmapUtSummary>(StringComparer.OrdinalIgnoreCase);
            var allUt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allUg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nozzles = new List<SpareHeatmapNozzleDetail>();

            foreach (var poc in EnumerateHitmapSparePocs())
            {
                if (!SpareNozzleRules.HasValidCoords(poc))
                    continue;

                string ut = string.IsNullOrWhiteSpace(poc.UtilityName) ? "(empty)" : poc.UtilityName.Trim();
                string ug = string.IsNullOrWhiteSpace(poc.UtilityGroupName) ? "(empty)" : poc.UtilityGroupName.Trim();
                // Filter 목록에서 empty 제외 (데이터 집계는 유지)
                if (!SpareNozzleRules.IsFilterLabelEmpty(ut))
                    allUt.Add(ut);
                if (!SpareNozzleRules.IsFilterLabelEmpty(ug))
                    allUg.Add(ug);

                // 단일 선택: UT Group 먼저, 그 안 UT.
                if (ugFilter != null && !string.Equals(ug, ugFilter, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (utFilter != null && !string.Equals(ut, utFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                report.EmptyNozzlePocCount++;
                int tx = (int)Math.Floor(poc.PosX / tile);
                int ty = (int)Math.Floor(poc.PosY / tile);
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
                        UtilityName = ut,
                        UtilityGroupName = ug
                    };
                    tileMap[key] = cell;
                }
                cell.NozzleCount++;
                cell.CapacitySizeSum += poc.Size > 0 ? poc.Size : 1;

                NodeInfo owner;
                _cache.TryGetNode(poc.OwnerId, out owner);
                nozzles.Add(new SpareHeatmapNozzleDetail
                {
                    Tx = tx,
                    Ty = ty,
                    InstanceId = poc.InstanceId,
                    OwnerId = poc.OwnerId,
                    Name = owner != null ? owner.Name : null,
                    Tag = owner != null ? owner.Tag : null,
                    PocName = poc.PocName,
                    UtilityName = ut,
                    UtilityGroupName = ug,
                    BimDesignInfo = poc.BimDesignInfo,
                    Size = poc.Size,
                    PosX = poc.PosX,
                    PosY = poc.PosY,
                    PosZ = poc.PosZ
                });

                SpareHeatmapUtSummary sum;
                if (!utMap.TryGetValue(ut, out sum))
                {
                    sum = new SpareHeatmapUtSummary { UtilityName = ut };
                    utMap[ut] = sum;
                }
                sum.NozzleCount++;
                sum.CapacitySizeSum += poc.Size > 0 ? poc.Size : 1;

                SpareHeatmapUtSummary gsum;
                if (!ugMap.TryGetValue(ug, out gsum))
                {
                    gsum = new SpareHeatmapUtSummary { UtilityGroupName = ug, UtilityName = ug };
                    ugMap[ug] = gsum;
                }
                gsum.NozzleCount++;
                gsum.CapacitySizeSum += poc.Size > 0 ? poc.Size : 1;
            }

            report.Tiles = tileMap.Values
                .OrderByDescending(t => t.NozzleCount)
                .ThenBy(t => t.UtilityName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            report.TileCount = report.Tiles.Count;
            report.Nozzles = nozzles
                .OrderBy(n => n.Tx)
                .ThenBy(n => n.Ty)
                .ThenBy(n => n.InstanceId)
                .ToList();
            report.ByUtility = utMap.Values
                .OrderByDescending(u => u.NozzleCount)
                .ThenBy(u => u.UtilityName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            report.ByUtilityGroup = ugMap.Values
                .OrderByDescending(u => u.NozzleCount)
                .ThenBy(u => u.UtilityGroupName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            report.UtilityNames = allUt.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            report.UtilityGroupNames = allUg.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            report.Spaces = _cache.Spaces == null ? new List<SpaceZone>() : _cache.Spaces.ToList();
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

        public SpareFilterMeta BuildFilterMeta()
        {
            var meta = new SpareFilterMeta { DbName = _cache.DbName };
            var byGroup = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var poc in EnumerateHitmapSparePocs())
            {
                if (!SpareNozzleRules.HasValidCoords(poc))
                    continue;
                string ut = string.IsNullOrWhiteSpace(poc.UtilityName) ? "(empty)" : poc.UtilityName.Trim();
                string ug = string.IsNullOrWhiteSpace(poc.UtilityGroupName) ? "(empty)" : poc.UtilityGroupName.Trim();
                if (SpareNozzleRules.IsFilterLabelEmpty(ug))
                    continue;
                HashSet<string> set;
                if (!byGroup.TryGetValue(ug, out set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    byGroup[ug] = set;
                }
                if (!SpareNozzleRules.IsFilterLabelEmpty(ut))
                    set.Add(ut);
            }
            meta.UtilityGroupNames = byGroup.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            meta.UtilitiesByGroup = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in byGroup)
            {
                meta.UtilitiesByGroup[kv.Key] = kv.Value.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            }
            meta.UtilityNames = meta.UtilitiesByGroup.Values
                .SelectMany(x => x)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            meta.Spaces = _cache.Spaces == null ? new List<SpaceZone>() : _cache.Spaces.ToList();
            return meta;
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
                        ExcludedUtGroup = !SpareNozzleRules.IsMatchingTargetEquipPoc(poc)
                    });
                }
                item.DefaultPoc = item.Pocs.FirstOrDefault(x => !x.ExcludedUtGroup) ?? item.Pocs.FirstOrDefault();
                preview.Equipment.Add(item);
            }
            return preview;
        }

        private List<NodeInfo> ResolveEquipment(SpareNozzleMatchRequest request)
        {
            string key = request.Key.Trim();
            if (request.LookupKind == SpareLookupKind.ConstructionCode)
            {
                return _cache.FindNodesByConstructionCode(key, request.IncludePartialTagMatch)
                    .Where(n => n != null
                        && n.Type == NodeType.Equipment
                        // 콤비 부속은 부모로 Trace/Matching — 부속 단독 제외
                        && n.ParentInstanceId == Guid.Empty)
                    .OrderBy(n => n.Tag ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n.InstanceId)
                    .ToList();
            }

            return _cache.FindNodesByTag(key, request.IncludePartialTagMatch)
                .Where(n => n != null
                    && n.Type == NodeType.Equipment
                    && n.ParentInstanceId == Guid.Empty)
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

        private IEnumerable<PocData> EnumerateHitmapSparePocs()
        {
            foreach (var poc in _cache.EnumeratePocs())
            {
                if (poc == null)
                    continue;
                NodeType type = _cache.GetNodeType(poc.OwnerId);
                if (SpareNozzleRules.IsHitmapSparePoc(poc, type))
                    yield return poc;
            }
        }

        private static void ApplyFlowCheck(SpareNozzleMatchRow row, PocData equipPoc, SpareCandidate cand)
        {
            if (row == null || equipPoc == null || cand == null || cand.Poc == null)
                return;
            var cfg = SlpmFlowConfig.Current();
            row.FlowMargin = cfg.Margin;
            row.EquipSlpm = cfg.GetSlpm(equipPoc.UtilityName, equipPoc.Size);
            row.NozzleSlpm = cfg.GetSlpm(equipPoc.UtilityName, cand.Poc.Size);
            row.FlowNg = cfg.IsFlowNg(row.EquipSlpm, row.NozzleSlpm);
        }

        /// <summary>
        /// BDI 매칭 선택 후에도 동일 UT·미사용 spare가 더 가까우면 대안 열에 표시(본매칭은 유지).
        /// </summary>
        private static void FillBetterAlternative(
            SpareNozzleMatchRow row,
            List<Tuple<double, SpareCandidate, bool>> ranked,
            SpareCandidate matched,
            double matchedDist,
            Dictionary<Guid, int> capacityUsed,
            PocData equipPoc)
        {
            if (row == null || ranked == null || matched == null || matched.Poc == null || equipPoc == null)
                return;

            for (int i = 0; i < ranked.Count; i++)
            {
                var cand = ranked[i].Item2;
                double dist = ranked[i].Item1;
                if (cand == null || cand.Poc == null)
                    continue;
                if (cand.Poc.InstanceId == matched.Poc.InstanceId)
                    continue;
                if (!(dist + 1e-6 < matchedDist))
                    continue;
                if (!SpareNozzleRules.IsSpareBdi(cand.Poc.BimDesignInfo)
                    && !SpareNozzleRules.IsSpareOrEmptyConn(cand.Poc.ReferenceTag))
                    continue;
                int slots = SpareNozzleRules.SizeCapacity(cand.Poc.Size, equipPoc.Size);
                if (slots <= 0)
                    continue;
                int used;
                capacityUsed.TryGetValue(cand.Poc.InstanceId, out used);
                if (used >= 1)
                    continue;

                row.BetterAltAvailable = true;
                row.BetterAltNozzleName = cand.Owner != null ? cand.Owner.Name : null;
                row.BetterAltNozzleTag = cand.Owner != null ? cand.Owner.Tag : null;
                row.BetterAltNozzlePocId = cand.Poc.InstanceId;
                row.BetterAltNozzleNumericId = cand.Owner != null ? cand.Owner.InstanceNumericId : 0;
                row.BetterAltNozzleSize = cand.Poc.Size;
                row.BetterAltDistanceMm = dist;
                row.BetterAltDistanceM = dist / 1000.0;
                row.BetterAltNozzleBdi = cand.Poc.BimDesignInfo;
                return;
            }
        }

        private static SpareNozzleMatchRow MatchedRow(
            NodeInfo eq,
            PocData poc,
            SpareNozzleMatchRequest request,
            SpareCandidate cand,
            double dist,
            int slots,
            int usedAfter,
            bool bdiMatched)
        {
            double ex = poc.PosX + request.OffsetX;
            double ey = poc.PosY + request.OffsetY;
            double ez = poc.PosZ + request.OffsetZ;
            int score = SpareNozzleRules.ConnectionScore(
                dist, cand.Poc.Size, poc.Size, cand.Poc.PosZ - ez);
            // SLA는 Web 설정 반경. BDI(거리 무제한 매칭)도 반경 초과면 표시만 함.
            double slaMm = request.RadiusMm > 0 ? request.RadiusMm : SpareNozzleRules.DefaultRadiusMm;
            bool sla = dist > slaMm + 1e-6;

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
            row.BdiMatched = bdiMatched;
            row.NozzleBdiConstructionCode = cand.Poc != null ? cand.Poc.BimDesignInfo : null;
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

        private void FillUnmatchedUtMapping(
            SpareNozzleMatchRow row,
            PocData poc,
            Dictionary<string, Dictionary<string, string>> utMap)
        {
            if (row == null || poc == null)
                return;
            string ut = (poc.UtilityName ?? string.Empty).Trim();
            Guid utId;
            if (_cache.TryGetUtilityIdByName(ut, out utId))
                row.UtilityId = utId;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            HashSet<string> compat;
            if (_cache.CompatibleUtilityNames != null
                && _cache.CompatibleUtilityNames.TryGetValue(ut, out compat)
                && compat != null)
            {
                foreach (var name in compat)
                {
                    if (string.IsNullOrWhiteSpace(name))
                        continue;
                    names.Add(name.Trim());
                    Guid mid;
                    if (_cache.TryGetUtilityIdByName(name, out mid) && mid != Guid.Empty)
                        ids.Add(mid.ToString("D"));
                }
            }

            if (utMap != null)
            {
                foreach (var group in utMap.Values)
                {
                    if (group == null)
                        continue;
                    string mapped;
                    if (group.TryGetValue(ut, out mapped) && !string.IsNullOrWhiteSpace(mapped))
                        names.Add(mapped.Trim());
                    foreach (var kv in group)
                    {
                        if (kv.Key == null || string.IsNullOrWhiteSpace(kv.Value))
                            continue;
                        if (string.Equals(kv.Value.Trim(), ut, StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(kv.Key))
                            names.Add(kv.Key.Trim());
                    }
                }
            }

            names.Remove(ut);
            row.MappedUtilityNames = names.Count == 0
                ? ""
                : string.Join(", ", names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
            row.MappedUtilityIds = ids.Count == 0
                ? ""
                : string.Join(", ", ids.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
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
                Sub2Name = eq.Sub2Name,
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
