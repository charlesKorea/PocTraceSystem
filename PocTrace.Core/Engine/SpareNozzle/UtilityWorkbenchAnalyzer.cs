using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Utility Intelligence Workbench 분석 레이어.
    /// NearestSpareNozzleMatcher 규칙을 재사용하며 매칭 엔진을 교체하지 않는다.
    /// 공급은 local nozzle capacity(연결/spare SLPM)이며 upstream 계통 공급은 검증하지 않음.
    /// </summary>
    public sealed class UtilityWorkbenchAnalyzer
    {
        private readonly IGraphCache _cache;

        public UtilityWorkbenchAnalyzer(IGraphCache cache)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
        }

        public UtilityWorkbenchReport Analyze(UtilityWorkbenchRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var floorCfg = FloorBandConfig.Current();
            var slpm = SlpmFlowConfig.Current();
            var report = new UtilityWorkbenchReport
            {
                DbName = _cache.DbName,
                InputKey = request.Key,
                LookupKind = request.LookupKind.ToString(),
                AnalyzedUtc = DateTime.UtcNow,
                FloorSource = floorCfg.Source,
                FloorConfidence = floorCfg.Confidence,
                SupplyModelScope = "LOCAL_NOZZLE_CAPACITY",
                SupplyModelNote =
                    "Available supply = local unconnected spare nozzle SLPM (Size→SLPM). " +
                    "Verified upstream/system pipe capacity is not available → not claimed."
            };

            if (string.IsNullOrWhiteSpace(request.Key))
            {
                report.Warnings.Add("EMPTY_KEY");
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
                report.OverallStatusText = StatusText(report.OverallStatus);
                return report;
            }

            var group = ResolveEquipmentGroup(request);
            report.EquipmentCount = group.Count;
            if (group.Count == 0)
            {
                report.Warnings.Add("EQUIPMENT_NOT_FOUND");
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
                report.OverallStatusText = StatusText(report.OverallStatus);
                return report;
            }

            var utMap = SpareNozzleRules.ResolveUtMap(_cache);
            double radius = SpareNozzleRules.ClampRadiusMm(request.RadiusMm);

            // Demand by floor+UT from matching-target equip POCs
            var demand = new Dictionary<string, DemandBucket>(StringComparer.OrdinalIgnoreCase);
            var equipFloorUncertain = false;
            foreach (var eq in group)
            {
                bool eqUncertain;
                string eqFloor = floorCfg.Classify(eq.PosZ, out eqUncertain);
                if (eqUncertain) equipFloorUncertain = true;

                var item = new WorkbenchEquipmentItem
                {
                    EquipmentId = eq.InstanceId,
                    Tag = eq.Tag,
                    Name = eq.Name,
                    ConstructionCode = eq.ConstructionCode,
                    FloorId = eqFloor,
                    FloorUncertain = eqUncertain,
                    PosX = eq.PosX,
                    PosY = eq.PosY,
                    PosZ = eq.PosZ
                };

                var pocs = _cache.GetPocsByOwner(eq.InstanceId)
                    .Where(p => p != null && SpareNozzleRules.IsMatchingTargetEquipPoc(p))
                    .ToList();
                item.PocCount = pocs.Count;
                foreach (var poc in pocs)
                {
                    bool pocUncertain;
                    string floor = floorCfg.Classify(poc.PosZ + request.OffsetZ, out pocUncertain);
                    if (pocUncertain) equipFloorUncertain = true;
                    string ut = (poc.UtilityName ?? "").Trim();
                    if (ut.Length == 0) continue;
                    double d = slpm.GetSlpm(ut, poc.Size);
                    if (d < 0)
                    {
                        report.Warnings.Add("SLPM_TABLE_MISS:" + ut);
                        d = 0;
                    }
                    item.DemandSlpm += d;
                    string key = FloorUtKey(floor, ut);
                    DemandBucket bucket;
                    if (!demand.TryGetValue(key, out bucket))
                    {
                        bucket = new DemandBucket { FloorId = floor, Utility = ut };
                        demand[key] = bucket;
                    }
                    bucket.DemandSlpm += d;
                    bucket.EquipmentIds.Add(eq.InstanceId);
                    if (pocUncertain) bucket.UncertainFloor = true;
                }
                report.Equipment.Add(item);
                report.MapPoints.Add(new WorkbenchMapPoint
                {
                    Kind = "equipment",
                    Id = eq.InstanceId.ToString("D"),
                    Label = string.IsNullOrWhiteSpace(eq.Tag) ? eq.Name : eq.Tag,
                    FloorId = eqFloor,
                    Utility = "",
                    X = eq.PosX,
                    Y = eq.PosY,
                    Z = eq.PosZ,
                    Slpm = item.DemandSlpm,
                    Status = item.DemandSlpm > 0 ? "DEMAND" : "EMPTY"
                });
            }

            // Local nozzle inventory by floor+UT (single pass → map points)
            var spareBuckets = new Dictionary<string, List<SpareNozzlePoint>>(StringComparer.OrdinalIgnoreCase);
            var connectedBuckets = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int mapSpareCap = 4000;
            int mapConnCap = 2000;
            foreach (var poc in _cache.EnumeratePocs())
            {
                if (poc == null || !SpareNozzleRules.HasValidCoords(poc))
                    continue;
                NodeType type = _cache.GetNodeType(poc.OwnerId);
                if (type != NodeType.Nozzle)
                    continue;
                if (SpareNozzleRules.IsExcludedUtGroup(poc.UtilityGroupName))
                    continue;
                string ut = (poc.UtilityName ?? "").Trim();
                if (ut.Length == 0) continue;
                bool uncertain;
                string floor = floorCfg.Classify(poc.PosZ, out uncertain);
                string key = FloorUtKey(floor, ut);
                double capacity = slpm.GetSlpm(ut, poc.Size);
                if (capacity < 0) capacity = 0;

                if (SpareNozzleRules.IsOutletEmpty(poc))
                {
                    if (!SpareNozzleRules.IsEmptyNozzlePoc(poc, type))
                        continue;
                    NodeInfo owner;
                    if (!_cache.TryGetNode(poc.OwnerId, out owner) || owner == null)
                        continue;
                    List<SpareNozzlePoint> list;
                    if (!spareBuckets.TryGetValue(key, out list))
                    {
                        list = new List<SpareNozzlePoint>();
                        spareBuckets[key] = list;
                    }
                    list.Add(new SpareNozzlePoint
                    {
                        Poc = poc,
                        Owner = owner,
                        FloorId = floor,
                        FloorUncertain = uncertain,
                        CapacitySlpm = capacity
                    });
                    if (report.MapPoints.Count(p => p.Kind == "spare") < mapSpareCap)
                    {
                        report.MapPoints.Add(new WorkbenchMapPoint
                        {
                            Kind = "spare",
                            Id = poc.InstanceId.ToString("D"),
                            Label = owner.Tag ?? owner.Name,
                            FloorId = floor,
                            Utility = ut,
                            X = poc.PosX,
                            Y = poc.PosY,
                            Z = poc.PosZ,
                            Slpm = capacity,
                            Status = capacity > 0 ? "SPARE" : "CAPACITY_UNKNOWN"
                        });
                    }
                }
                else
                {
                    double cur;
                    connectedBuckets.TryGetValue(key, out cur);
                    connectedBuckets[key] = cur + capacity;
                    if (report.MapPoints.Count(p => p.Kind == "connected") < mapConnCap)
                    {
                        report.MapPoints.Add(new WorkbenchMapPoint
                        {
                            Kind = "connected",
                            Id = poc.InstanceId.ToString("D"),
                            Label = ut,
                            FloorId = floor,
                            Utility = ut,
                            X = poc.PosX,
                            Y = poc.PosY,
                            Z = poc.PosZ,
                            Slpm = capacity,
                            Status = "CONNECTED"
                        });
                    }
                }
            }

            // Utility rows + deficits + Top3 recommendations with capacity reservation
            var reserved = new Dictionary<Guid, double>(); // remaining capacity by nozzle poc
            var utilRows = new List<WorkbenchUtilityRow>();
            var deficits = new List<WorkbenchDeficitItem>();

            foreach (var kv in demand.OrderBy(x => x.Value.FloorId).ThenBy(x => x.Value.Utility))
            {
                var bucket = kv.Value;
                string key = FloorUtKey(bucket.FloorId, bucket.Utility);
                List<SpareNozzlePoint> spares;
                if (!spareBuckets.TryGetValue(key, out spares) || spares == null)
                    spares = new List<SpareNozzlePoint>();
                double spareSum = spares.Sum(s => s.CapacitySlpm);
                double connected;
                connectedBuckets.TryGetValue(key, out connected);

                double margin = spareSum - bucket.DemandSlpm;
                double deficit = margin < 0 ? -margin : 0;
                var status = ClassifyStatus(bucket.DemandSlpm, spareSum, floorCfg.WarningMarginRatio, hasSlpmData: true);

                var row = new WorkbenchUtilityRow
                {
                    Utility = bucket.Utility,
                    FloorId = bucket.FloorId,
                    EquipmentCount = bucket.EquipmentIds.Count,
                    DemandSlpm = Round(bucket.DemandSlpm),
                    LocalConnectedSlpm = Round(connected),
                    LocalSpareSlpm = Round(spareSum),
                    RemainingSpareSlpm = Round(Math.Max(0, spareSum)),
                    DeficitSlpm = Round(deficit),
                    MarginSlpm = Round(margin),
                    Status = status,
                    StatusText = StatusText(status),
                    SpareCandidateCount = spares.Count
                };

                // Seed equipment for distance: first group eq on this floor with this UT demand
                NodeInfo seedEq = group.FirstOrDefault(e => bucket.EquipmentIds.Contains(e.InstanceId));
                PocData seedPoc = null;
                if (seedEq != null)
                {
                    seedPoc = _cache.GetPocsByOwner(seedEq.InstanceId)
                        .Where(p => p != null
                            && SpareNozzleRules.IsMatchingTargetEquipPoc(p)
                            && SpareNozzleRules.UtNamesMatch(p.UtilityName, bucket.Utility, utMap, _cache.CompatibleUtilityNames))
                        .OrderBy(p => p.ConnectionOrder ?? int.MaxValue)
                        .FirstOrDefault();
                }

                var recs = RankRecommendations(
                    seedEq, seedPoc, request, bucket, spares, reserved, utMap, radius, slpm, floorCfg);
                row.Recommendations = recs;
                utilRows.Add(row);

                if (status == WorkbenchSupplyStatus.Deficit || status == WorkbenchSupplyStatus.Warning)
                {
                    deficits.Add(new WorkbenchDeficitItem
                    {
                        FloorId = bucket.FloorId,
                        Utility = bucket.Utility,
                        DemandSlpm = row.DemandSlpm,
                        AvailableSpareSlpm = row.LocalSpareSlpm,
                        DeficitSlpm = row.DeficitSlpm,
                        AffectedEquipmentCount = row.EquipmentCount,
                        PotentialSpareCount = row.SpareCandidateCount,
                        RecommendationStatus = recs.Count > 0 ? "CANDIDATES_READY" : "NO_CANDIDATE",
                        Recommendations = recs
                    });
                }
            }

            report.Utilities = utilRows;
            report.Deficits = deficits
                .OrderByDescending(d => d.DeficitSlpm)
                .ThenBy(d => d.FloorId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.Utility, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Floor cards (1F/2F/3F order from config)
            var floorIds = floorCfg.Bands.Select(b => b.Id).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
            foreach (string floorId in floorIds)
            {
                var floorUtils = utilRows.Where(u => string.Equals(u.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                var floorEquip = report.Equipment.Where(e => string.Equals(e.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                double demandSum = floorUtils.Sum(u => u.DemandSlpm);
                double spareSum = floorUtils.Sum(u => u.LocalSpareSlpm);
                double connSum = floorUtils.Sum(u => u.LocalConnectedSlpm);
                // Also count spare on floor with no demand UT
                foreach (var sk in spareBuckets)
                {
                    if (!sk.Key.StartsWith(floorId + "|", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (floorUtils.Any(u => FloorUtKey(u.FloorId, u.Utility).Equals(sk.Key, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    spareSum += sk.Value.Sum(x => x.CapacitySlpm);
                }
                double margin = spareSum - demandSum;
                var st = demandSum <= 0 && spareSum <= 0 && floorEquip.Count == 0
                    ? WorkbenchSupplyStatus.DataInsufficient
                    : ClassifyStatus(demandSum, spareSum, floorCfg.WarningMarginRatio, true);
                report.Floors.Add(new WorkbenchFloorSummary
                {
                    FloorId = floorId,
                    EquipmentCount = floorEquip.Count,
                    DemandSlpm = Round(demandSum),
                    LocalSpareSlpm = Round(spareSum),
                    LocalConnectedSlpm = Round(connSum),
                    MarginSlpm = Round(margin),
                    UtilizationRatio = spareSum > 0 ? Round(demandSum / spareSum) : (demandSum > 0 ? 9.99 : 0),
                    AffectedUtilityCount = floorUtils.Count(u => u.Status == WorkbenchSupplyStatus.Deficit || u.Status == WorkbenchSupplyStatus.Warning),
                    Status = st,
                    StatusText = StatusText(st),
                    HasUncertainFloorPoints = equipFloorUncertain && floorEquip.Any(e => e.FloorUncertain)
                });
            }

            report.TotalDemandSlpm = Round(report.Utilities.Sum(u => u.DemandSlpm));
            report.LocalSpareSlpm = Round(report.Utilities.Sum(u => u.LocalSpareSlpm));
            report.LocalConnectedSlpm = Round(report.Utilities.Sum(u => u.LocalConnectedSlpm));
            report.SupplyMarginSlpm = Round(report.LocalSpareSlpm - report.TotalDemandSlpm);
            report.DeficitUtilityCount = report.Deficits.Count(d => d.DeficitSlpm > 0);
            report.OverallStatus = ClassifyStatus(
                report.TotalDemandSlpm, report.LocalSpareSlpm, floorCfg.WarningMarginRatio, true);
            if (report.Warnings.Any(w => w.StartsWith("SLPM_TABLE_MISS", StringComparison.Ordinal))
                && report.TotalDemandSlpm <= 0 && report.LocalSpareSlpm <= 0)
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
            report.OverallStatusText = StatusText(report.OverallStatus);
            if (string.Equals(floorCfg.Confidence, "estimated", StringComparison.OrdinalIgnoreCase))
                report.Warnings.Add("FLOOR_CLASSIFICATION_ESTIMATED_Z_BAND");
            report.Warnings.Add("SUPPLY_SCOPE_LOCAL_NOZZLE_NOT_SYSTEM");
            report.DataQuality = new WorkbenchDataQuality
            {
                FloorAssignment = "ESTIMATED",
                DemandConversion = report.Warnings.Any(w => w.StartsWith("SLPM_TABLE_MISS", StringComparison.Ordinal))
                    ? "ESTIMATED"
                    : "CONFIRMED",
                SpareCapacity = "ESTIMATED",
                SystemSupply = "UNAVAILABLE",
                DistanceKind = "ESTIMATED",
                Unit = "SLPM",
                SizeToSlpmSource = SlpmFlowConfig.FileName,
                Notes = new List<string>
                {
                    "Floor from configurable Z bands (FloorBands.json), not Floor DB column.",
                    "Supply margin uses local unconnected spare SLPM only.",
                    "Distance is 3D straight-line, not pipe route length.",
                    "Simulation/compare are read-only; DDW is never written."
                }
            };
            // Mark deficit equipment on map
            var deficitFloors = new HashSet<string>(
                report.Deficits.Where(d => d.DeficitSlpm > 0).Select(d => d.FloorId ?? ""),
                StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < report.MapPoints.Count; i++)
            {
                var mp = report.MapPoints[i];
                if (mp.Kind == "equipment" && deficitFloors.Contains(mp.FloorId ?? ""))
                    mp.Status = "DEFICIT";
            }
            return report;
        }

        private List<WorkbenchRecommendation> RankRecommendations(
            NodeInfo seedEq,
            PocData seedPoc,
            UtilityWorkbenchRequest request,
            DemandBucket bucket,
            List<SpareNozzlePoint> spares,
            Dictionary<Guid, double> reserved,
            Dictionary<string, Dictionary<string, string>> utMap,
            double radiusMm,
            SlpmFlowConfig slpm,
            FloorBandConfig floorCfg)
        {
            var result = new List<WorkbenchRecommendation>();
            if (seedEq == null || seedPoc == null || spares == null || spares.Count == 0)
                return result;

            double ex = seedPoc.PosX + request.OffsetX;
            double ey = seedPoc.PosY + request.OffsetY;
            double ez = seedPoc.PosZ + request.OffsetZ;
            double need = Math.Max(0, bucket.DemandSlpm);

            var scored = new List<Tuple<int, SpareNozzlePoint, double, double, bool, List<string>>>();
            foreach (var sp in spares)
            {
                if (!SpareNozzleRules.UtNamesMatch(
                        seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    continue;

                double dist = SpareNozzleRules.Distance3D(ex, ey, ez, sp.Poc.PosX, sp.Poc.PosY, sp.Poc.PosZ);
                bool bdi = SpareNozzleRules.IsBdiConstructionMatch(seedEq.ConstructionCode, sp.Poc.BimDesignInfo);
                if (!bdi && dist > radiusMm)
                    continue;

                double remaining;
                if (!reserved.TryGetValue(sp.Poc.InstanceId, out remaining))
                    remaining = sp.CapacitySlpm;
                if (remaining <= 0)
                    continue;

                bool capacityOk = remaining + 1e-9 >= Math.Min(need, sp.CapacitySlpm) || remaining > 0;
                bool capacityVerified = sp.CapacitySlpm > 0;
                var why = new List<string>();
                if (bdi) why.Add("BDI construction match");
                if (SpareNozzleRules.UtNamesMatch(seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    why.Add("Utility compatibility");
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    why.Add("Same floor band");
                else
                    why.Add("Different floor band");
                why.Add("3D straight-line distance (not pipe route)");

                int score = SpareNozzleRules.ConnectionScore(dist, sp.Poc.Size, seedPoc.Size, sp.Poc.PosZ - ez);
                if (bdi) score += 15;
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    score += 10;
                if (!capacityVerified)
                    score -= 20;
                else if (remaining + 1e-9 < need)
                    score -= 10;
                if (score < 0) score = 0;
                if (score > 100) score = 100;

                // Hard constraint: must have some remaining capacity when SLPM known
                if (capacityVerified && remaining <= 0)
                    continue;

                scored.Add(Tuple.Create(score, sp, dist, remaining, capacityOk && capacityVerified, why));
            }

            scored = scored
                .OrderByDescending(t => t.Item1)
                .ThenBy(t => t.Item3)
                .ThenBy(t => t.Item2.Poc.InstanceId)
                .Take(3)
                .ToList();

            int rank = 1;
            foreach (var t in scored)
            {
                var sp = t.Item2;
                double take = Math.Min(t.Item4, need > 0 ? need : t.Item4);
                reserved[sp.Poc.InstanceId] = Math.Max(0, t.Item4 - take);
                string status = !t.Item5
                    ? "CAPACITY NOT VERIFIED"
                    : (t.Item4 + 1e-9 < need ? "Capacity Warning" : "Suitable");
                result.Add(new WorkbenchRecommendation
                {
                    Rank = rank++,
                    NozzleTag = sp.Owner.Tag,
                    NozzleName = sp.Owner.Name,
                    NozzlePocId = sp.Poc.InstanceId,
                    Utility = sp.Poc.UtilityName,
                    FloorId = sp.FloorId,
                    FloorUncertain = sp.FloorUncertain,
                    DistanceM = Math.Round(t.Item3 / 1000.0, 3),
                    FloorDeltaM = Math.Round(Math.Abs(sp.Poc.PosZ - ez) / 1000.0, 3),
                    CapacitySlpm = Round(sp.CapacitySlpm),
                    RequiredSlpm = Round(need),
                    RemainingAfterAllocSlpm = Round(Math.Max(0, t.Item4 - take)),
                    CapacityVerified = t.Item5,
                    CapacityNote = t.Item5 ? "Size→SLPM local estimate" : "CAPACITY NOT VERIFIED",
                    Status = status,
                    Score = t.Item1,
                    Why = t.Item6,
                    DistanceKind = "3d-straight-line",
                    NozzleX = sp.Poc.PosX,
                    NozzleY = sp.Poc.PosY,
                    NozzleZ = sp.Poc.PosZ,
                    EquipX = ex,
                    EquipY = ey,
                    EquipZ = ez
                });
            }
            return result;
        }

        /// <summary>같은 Tag 또는 같은 건설코드 설비 그룹 (부모만).</summary>
        private List<NodeInfo> ResolveEquipmentGroup(UtilityWorkbenchRequest request)
        {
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
            // Always keep seeds even if excluded? Prefer include seeds that matched search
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

        private static WorkbenchSupplyStatus ClassifyStatus(
            double demand, double spareLocal, double warningRatio, bool hasSlpmData)
        {
            if (!hasSlpmData)
                return WorkbenchSupplyStatus.DataInsufficient;
            if (demand <= 0 && spareLocal <= 0)
                return WorkbenchSupplyStatus.DataInsufficient;
            double margin = spareLocal - demand;
            if (margin >= 0)
            {
                double needPad = demand * Math.Max(0, warningRatio);
                if (margin < needPad && demand > 0)
                    return WorkbenchSupplyStatus.Warning;
                return WorkbenchSupplyStatus.Sufficient;
            }
            return WorkbenchSupplyStatus.Deficit;
        }

        private static string StatusText(WorkbenchSupplyStatus status)
        {
            switch (status)
            {
                case WorkbenchSupplyStatus.Sufficient: return "SUFFICIENT";
                case WorkbenchSupplyStatus.Warning: return "WARNING";
                case WorkbenchSupplyStatus.Deficit: return "DEFICIT";
                default: return "DATA INSUFFICIENT";
            }
        }

        private static string FloorUtKey(string floor, string ut)
        {
            return (floor ?? "UNKNOWN") + "|" + (ut ?? "");
        }

        private static double Round(double v)
        {
            return Math.Round(v, 3);
        }

        private sealed class DemandBucket
        {
            public string FloorId;
            public string Utility;
            public double DemandSlpm;
            public bool UncertainFloor;
            public HashSet<Guid> EquipmentIds = new HashSet<Guid>();
        }

        private sealed class SpareNozzlePoint
        {
            public PocData Poc;
            public NodeInfo Owner;
            public string FloorId;
            public bool FloorUncertain;
            public double CapacitySlpm;
        }
    }
}
