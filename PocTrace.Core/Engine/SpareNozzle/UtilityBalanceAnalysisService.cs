using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// 층×UT 균형·Deficit·할당·전체 KPI.
    /// SUFFICIENT = 모든 층×UT가 BDI(+UT 매핑) 기준으로 만족. 총합 여유만으로 판정하지 않음.
    /// </summary>
    public sealed class UtilityBalanceAnalysisService
    {
        private readonly IGraphCache _cache;
        private readonly FloorClassificationService _floors;
        private readonly UtilityNozzleRecommendationService _recommendations;
        private readonly SlpmFlowConfig _slpm;

        public UtilityBalanceAnalysisService(
            IGraphCache cache,
            FloorClassificationService floors = null,
            UtilityNozzleRecommendationService recommendations = null,
            SlpmFlowConfig slpm = null)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
            _floors = floors ?? new FloorClassificationService();
            _recommendations = recommendations ?? new UtilityNozzleRecommendationService(cache);
            _slpm = slpm ?? SlpmFlowConfig.Current();
        }

        public void Populate(
            UtilityWorkbenchReport report,
            UtilityWorkbenchRequest request,
            IReadOnlyList<NodeInfo> group,
            WorkbenchDemandResult demand,
            WorkbenchSupplyInventory supply,
            Dictionary<string, Dictionary<string, string>> utMap,
            double radiusMm)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (group == null) throw new ArgumentNullException(nameof(group));
            if (demand == null) throw new ArgumentNullException(nameof(demand));
            if (supply == null) throw new ArgumentNullException(nameof(supply));

            report.DemandLines = demand.DemandLines ?? new List<WorkbenchDemandLine>();

            var reservedSlpm = new Dictionary<Guid, double>();
            var reservedSlots = new Dictionary<Guid, int>();
            var assignments = BuildAssignments(
                group, request, supply, utMap, radiusMm, reservedSlpm, reservedSlots);
            report.Assignments = assignments;

            // 추천용 예약은 할당과 분리(대안 탐색이 할당에 막히지 않도록 재시작)
            reservedSlpm = new Dictionary<Guid, double>();
            reservedSlots = new Dictionary<Guid, int>();
            // 할당에서 이미 쓴 슬롯은 추천에서 차감
            foreach (var a in assignments)
            {
                if (a.NozzlePocId == Guid.Empty) continue;
                int left;
                if (!reservedSlots.TryGetValue(a.NozzlePocId, out left))
                {
                    // SizeCapacity 초기값은 할당 시 사용분 반영을 위해 재계산 대신 1 차감 누적
                    reservedSlots[a.NozzlePocId] = Math.Max(0, a.SizeCapacitySlots - 1);
                }
                else
                    reservedSlots[a.NozzlePocId] = Math.Max(0, left - 1);
                if (a.NozzleSlpm > 0)
                {
                    double rem;
                    reservedSlpm.TryGetValue(a.NozzlePocId, out rem);
                    if (rem <= 0 && !reservedSlpm.ContainsKey(a.NozzlePocId))
                        rem = a.NozzleSlpm;
                    reservedSlpm[a.NozzlePocId] = Math.Max(0, rem - a.EquipSlpm);
                }
            }

            var utilRows = new List<WorkbenchUtilityRow>();
            var deficits = new List<WorkbenchDeficitItem>();

            foreach (var kv in demand.DemandByFloorUt.OrderBy(x => x.Value.FloorId).ThenBy(x => x.Value.Utility))
            {
                var bucket = kv.Value;
                string key = WorkbenchAnalysisSupport.FloorUtKey(bucket.FloorId, bucket.Utility);
                List<WorkbenchSparePoint> localSpares;
                if (!supply.SpareByFloorUt.TryGetValue(key, out localSpares) || localSpares == null)
                    localSpares = new List<WorkbenchSparePoint>();
                double spareSum = localSpares.Sum(s => s.CapacitySlpm);
                double connected;
                supply.ConnectedSlpmByFloorUt.TryGetValue(key, out connected);

                var utSpares = _recommendations.CollectUtCompatibleSpares(bucket.Utility, supply, utMap);

                // BDI 만족: 해당 층×UT 수요 라인 중 BDI 할당된 SLPM / 수요
                var lines = report.DemandLines
                    .Where(l => string.Equals(l.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(l.Utility, bucket.Utility, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                double demandSlpm = bucket.DemandSlpm;
                double bdiCovered = 0;
                foreach (var line in lines)
                {
                    var asg = assignments.FirstOrDefault(a => a.EquipPocId == line.EquipPocId);
                    if (asg != null && asg.BdiMatched && asg.NozzlePocId != Guid.Empty)
                        bdiCovered += line.DemandSlpm;
                }
                double satPct = demandSlpm <= 0
                    ? 100
                    : WorkbenchAnalysisSupport.Round(100.0 * Math.Min(1.0, bdiCovered / demandSlpm));

                WorkbenchSupplyStatus status;
                if (demandSlpm <= 0 && spareSum <= 0)
                    status = WorkbenchSupplyStatus.DataInsufficient;
                else if (satPct + 1e-9 >= 100)
                    status = WorkbenchSupplyStatus.Sufficient;
                else if (satPct >= Math.Max(0, 100 - _floors.WarningMarginRatio * 100))
                    status = WorkbenchSupplyStatus.Warning;
                else
                    status = WorkbenchSupplyStatus.Deficit;

                double margin = spareSum - demandSlpm;
                double deficitAmt = margin < 0 ? -margin : 0;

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

                // Find Alternative: 1F↔3F 제외 · UT호환 · 타설비 BDI 제외 · SizeCapacity
                var eligibleSpares = utSpares
                    .Where(sp => sp != null
                        && FloorBandConfig.AreFloorsMappable(sp.FloorId, bucket.FloorId))
                    .ToList();
                var recs = _recommendations.Rank(
                    seedEq, seedPoc, request, bucket, eligibleSpares,
                    reservedSlpm, reservedSlots, utMap, radiusMm,
                    take: 5, preferBdiOnly: false);

                var floorUtAssign = assignments.Where(a =>
                    string.Equals(a.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(a.Utility, bucket.Utility, StringComparison.OrdinalIgnoreCase)).ToList();
                double assignedSupply = floorUtAssign.Where(a => a.NozzlePocId != Guid.Empty).Sum(a => a.NozzleSlpm);
                double assignedSat = demandSlpm <= 0
                    ? 100
                    : WorkbenchAnalysisSupport.Round(100.0 * Math.Min(1.0, assignedSupply / demandSlpm));
                int codeTagged = localSpares.Count(s =>
                    s != null && s.Poc != null && !string.IsNullOrWhiteSpace(s.Poc.BimDesignInfo));
                var spareBdiIds = new HashSet<Guid>();
                foreach (var sp in utSpares)
                {
                    if (sp == null || sp.Poc == null || sp.Poc.InstanceId == Guid.Empty)
                        continue;
                    if (!string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!SpareNozzleRules.IsSpareBdi(sp.Poc.BimDesignInfo))
                        continue;
                    spareBdiIds.Add(sp.Poc.InstanceId);
                }

                var row = new WorkbenchUtilityRow
                {
                    Utility = bucket.Utility,
                    FloorId = bucket.FloorId,
                    EquipmentCount = bucket.EquipmentIds.Count,
                    EquipPocCount = floorUtAssign.Count,
                    PlacedNozzleCount = floorUtAssign.Count(a => a.NozzlePocId != Guid.Empty),
                    CodeTaggedNozzleCount = codeTagged,
                    SpareBdiNozzleCount = spareBdiIds.Count,
                    MappedUtilities = SpareNozzleRules.JoinMappedUtilityNames(
                        bucket.Utility, utMap, _cache.CompatibleUtilityNames),
                    DemandSlpm = WorkbenchAnalysisSupport.Round(demandSlpm),
                    LocalConnectedSlpm = WorkbenchAnalysisSupport.Round(connected),
                    LocalSpareSlpm = WorkbenchAnalysisSupport.Round(spareSum),
                    RemainingSpareSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, spareSum)),
                    DeficitSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, demandSlpm - bdiCovered)),
                    MarginSlpm = WorkbenchAnalysisSupport.Round(margin),
                    SatisfactionRatePct = satPct,
                    BdiEligibleSlpm = WorkbenchAnalysisSupport.Round(bdiCovered),
                    AssignedNozzleSlpm = WorkbenchAnalysisSupport.Round(assignedSupply),
                    AssignedSatPct = assignedSat,
                    Status = status,
                    StatusText = WorkbenchAnalysisSupport.StatusText(status),
                    SpareCandidateCount = eligibleSpares.Count,
                    Recommendations = recs
                };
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
                        SatisfactionRatePct = satPct,
                        AffectedEquipmentCount = row.EquipmentCount,
                        PotentialSpareCount = utSpares.Count,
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

                var floorIds = _floors.Config.Bands.Select(b => b.Id).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
            foreach (string floorId in floorIds)
            {
                var floorUtils = utilRows.Where(u => string.Equals(u.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                var floorEquip = report.Equipment.Where(e => string.Equals(e.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                var floorAssign = assignments.Where(a =>
                    string.Equals(a.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                double demandSum = floorUtils.Sum(u => u.DemandSlpm);
                double spareSum = floorUtils.Sum(u => u.LocalSpareSlpm);
                double connSum = floorUtils.Sum(u => u.LocalConnectedSlpm);
                double bdiSupply = floorUtils.Sum(u => u.BdiEligibleSlpm);
                double deficitSupply = floorUtils.Sum(u => u.DeficitSlpm);
                foreach (var sk in supply.SpareByFloorUt)
                {
                    if (!sk.Key.StartsWith(floorId + "|", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (floorUtils.Any(u => WorkbenchAnalysisSupport.FloorUtKey(u.FloorId, u.Utility)
                            .Equals(sk.Key, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    spareSum += sk.Value.Sum(x => x.CapacitySlpm);
                }
                double floorMargin = spareSum - demandSum;
                double floorSat = 100;
                if (floorUtils.Count > 0 && floorUtils.Sum(u => u.DemandSlpm) > 0)
                {
                    double cov = floorUtils.Sum(u => u.BdiEligibleSlpm);
                    double dem = floorUtils.Sum(u => u.DemandSlpm);
                    floorSat = WorkbenchAnalysisSupport.Round(100.0 * Math.Min(1.0, cov / dem));
                }
                var st = WorkbenchAnalysisSupport.ClassifyOverallFromUtRows(floorUtils);
                if (demandSum <= 0 && spareSum <= 0 && floorEquip.Count == 0)
                    st = WorkbenchSupplyStatus.DataInsufficient;
                int eqCount = floorEquip.Count;
                report.Floors.Add(new WorkbenchFloorSummary
                {
                    FloorId = floorId,
                    EquipmentCount = eqCount,
                    PocCount = eqCount == 0 ? 0 : floorAssign.Count,
                    UtCount = eqCount == 0 ? 0 : floorUtils.Select(u => u.Utility).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                    DemandSlpm = WorkbenchAnalysisSupport.Round(demandSum),
                    LocalSpareSlpm = WorkbenchAnalysisSupport.Round(spareSum),
                    LocalConnectedSlpm = WorkbenchAnalysisSupport.Round(connSum),
                    MarginSlpm = WorkbenchAnalysisSupport.Round(floorMargin),
                    UtilizationRatio = spareSum > 0 ? WorkbenchAnalysisSupport.Round(demandSum / spareSum) : (demandSum > 0 ? 9.99 : 0),
                    SatisfactionRatePct = eqCount == 0 ? 0 : floorSat,
                    BdiSupplySlpm = WorkbenchAnalysisSupport.Round(bdiSupply),
                    DeficitSupplySlpm = WorkbenchAnalysisSupport.Round(deficitSupply),
                    BetterNozzleCount = floorAssign.Count(HasCloserSimulation),
                    PlacedNozzleCount = floorAssign.Count(a => a.NozzlePocId != Guid.Empty),
                    AffectedUtilityCount = floorUtils.Count(u => u.Status == WorkbenchSupplyStatus.Deficit || u.Status == WorkbenchSupplyStatus.Warning),
                    Status = st,
                    StatusText = WorkbenchAnalysisSupport.StatusText(st),
                    HasUncertainFloorPoints = demand.EquipFloorUncertain && floorEquip.Any(e => e.FloorUncertain)
                });
            }

            report.TotalDemandSlpm = WorkbenchAnalysisSupport.Round(report.Utilities.Sum(u => u.DemandSlpm));
            report.LocalSpareSlpm = WorkbenchAnalysisSupport.Round(report.Utilities.Sum(u => u.LocalSpareSlpm));
            report.LocalConnectedSlpm = WorkbenchAnalysisSupport.Round(report.Utilities.Sum(u => u.LocalConnectedSlpm));
            report.SupplyMarginSlpm = WorkbenchAnalysisSupport.Round(report.LocalSpareSlpm - report.TotalDemandSlpm);
            report.DeficitUtilityCount = report.Utilities.Count(u => u.Status == WorkbenchSupplyStatus.Deficit);
            report.PlacedNozzleCount = assignments.Count(a => a.NozzlePocId != Guid.Empty);
            report.BetterNozzleCount = assignments.Count(HasCloserSimulation);
            report.OverallStatus = WorkbenchAnalysisSupport.ClassifyOverallFromUtRows(report.Utilities);
            if (report.Warnings.Any(w => w.StartsWith("SLPM_TABLE_MISS", StringComparison.Ordinal))
                && report.TotalDemandSlpm <= 0 && report.LocalSpareSlpm <= 0)
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
            report.OverallStatusText = WorkbenchAnalysisSupport.StatusText(report.OverallStatus);
            if (report.TotalDemandSlpm > 0)
            {
                double cov = report.Utilities.Sum(u => u.BdiEligibleSlpm);
                report.OverallSatisfactionRatePct = WorkbenchAnalysisSupport.Round(
                    100.0 * Math.Min(1.0, cov / report.TotalDemandSlpm));
            }
            else
                report.OverallSatisfactionRatePct = 0;
        }

        private List<WorkbenchAssignmentRow> BuildAssignments(
            IReadOnlyList<NodeInfo> group,
            UtilityWorkbenchRequest request,
            WorkbenchSupplyInventory supply,
            Dictionary<string, Dictionary<string, string>> utMap,
            double radiusMm,
            Dictionary<Guid, double> reservedSlpm,
            Dictionary<Guid, int> reservedSlots)
        {
            var rows = new List<WorkbenchAssignmentRow>();
            var allSpares = new List<WorkbenchSparePoint>();
            foreach (var kv in supply.SpareByFloorUt)
            {
                if (kv.Value != null) allSpares.AddRange(kv.Value);
            }

            foreach (var eq in group.OrderBy(e => e.Tag ?? "", StringComparer.OrdinalIgnoreCase))
            {
                // 할당·층 집계 층은 설비 좌표 기준 (POC Z 사용 금지).
                bool unc;
                string eqFloor = _floors.Classify(eq.PosZ + request.OffsetZ, out unc);
                var pocs = _cache.GetPocsByOwner(eq.InstanceId)
                    .Where(p => p != null && SpareNozzleRules.IsMatchingTargetEquipPoc(p))
                    .OrderBy(p => p.ConnectionOrder ?? int.MaxValue)
                    .ThenBy(p => p.InstanceId)
                    .ToList();
                foreach (var poc in pocs)
                {
                    string ut = (poc.UtilityName ?? "").Trim();
                    if (ut.Length == 0) continue;
                    double slpm = _slpm.GetSlpm(ut, poc.Size);
                    if (slpm < 0) slpm = 0;

                    var bucket = new WorkbenchDemandBucket
                    {
                        FloorId = eqFloor,
                        Utility = ut,
                        DemandSlpm = slpm
                    };
                    var utSpares = allSpares
                        .Where(sp => SpareNozzleRules.UtNamesMatch(ut, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                        .ToList();

                    // 1차: BDI, 2차: 반경. 동일층 필수 아님 · 1F↔3F만 제외 · 타설비 BDI 노즐 제외.
                    var primaryList = _recommendations.Rank(
                        eq, poc, request, bucket, utSpares,
                        reservedSlpm, reservedSlots, utMap, radiusMm,
                        take: 1, preferBdiOnly: true);
                    if (primaryList.Count == 0)
                    {
                        primaryList = _recommendations.Rank(
                            eq, poc, request, bucket, utSpares,
                            reservedSlpm, reservedSlots, utMap, radiusMm,
                            take: 1, preferBdiOnly: false);
                    }
                    var alts = _recommendations.Rank(
                        eq, poc, request, bucket, utSpares,
                        new Dictionary<Guid, double>(reservedSlpm),
                        new Dictionary<Guid, int>(reservedSlots),
                        utMap, radiusMm,
                        take: 3, preferBdiOnly: false);

                    var best = primaryList.FirstOrDefault();
                    var row = new WorkbenchAssignmentRow
                    {
                        EquipmentId = eq.InstanceId,
                        Tag = eq.Tag,
                        ObjectName = eq.Name,
                        ConstructionCode = eq.ConstructionCode,
                        FloorId = eqFloor,
                        Utility = ut,
                        EquipPocId = poc.InstanceId,
                        EquipPocName = poc.PocName,
                        EquipSize = poc.Size,
                        EquipSlpm = WorkbenchAnalysisSupport.Round(slpm),
                        Alternatives = alts
                    };
                    if (best != null)
                    {
                        row.NozzlePocId = best.NozzlePocId;
                        row.NozzleOwnerId = best.NozzleOwnerId;
                        row.NozzleTag = best.NozzleTag;
                        row.NozzleName = string.IsNullOrWhiteSpace(best.NozzleName) ? best.NozzleTag : best.NozzleName;
                        row.NozzleUtility = best.Utility ?? "";
                        row.NozzleSize = best.NozzleSize;
                        row.NozzleSlpm = best.CapacitySlpm;
                        row.NozzleBdi = best.NozzleBdi ?? "";
                        string bdiCode;
                        string bdiNum;
                        row.NozzleNumber = SpareNozzleRules.TryParseBdi(row.NozzleBdi, out bdiCode, out bdiNum)
                            ? bdiNum
                            : "";
                        row.BdiMatched = best.BdiMatched;
                        row.UtMapped = true;
                        row.DistanceM = best.DistanceM;
                        row.Score = best.Score;
                        row.SizeCapacitySlots = SpareNozzleRules.SizeCapacity(best.NozzleSize, poc.Size);
                        row.Status = best.BdiMatched ? "BDI" : (best.CapacityVerified ? "RADIUS" : "CAPACITY NOT VERIFIED");
                    }
                    else
                    {
                        row.Status = "UNMATCHED";
                        row.UtMapped = utSpares.Count > 0;
                    }
                    rows.Add(row);
                }
            }
            return rows;
        }

        /// <summary>삼우 BDI 노즐보다 직선거리가 짧은 후보가 있을 때만 Simulation 건수로 센다.</summary>
        private static bool HasCloserSimulation(WorkbenchAssignmentRow row)
        {
            if (row == null || !row.BdiMatched || row.NozzlePocId == Guid.Empty || row.Alternatives == null)
                return false;
            foreach (var alt in row.Alternatives)
            {
                if (alt == null || alt.NozzlePocId == Guid.Empty || alt.NozzlePocId == row.NozzlePocId)
                    continue;
                if (alt.DistanceM + 1e-6 < row.DistanceM)
                    return true;
            }
            return false;
        }
    }
}
