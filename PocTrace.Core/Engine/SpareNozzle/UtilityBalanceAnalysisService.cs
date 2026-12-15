using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 5: floor+UT 균형·Deficit·층 카드·전체 KPI.
    /// 추천은 Phase 6 서비스를 호출해 행에 부착한다.
    /// </summary>
    public sealed class UtilityBalanceAnalysisService
    {
        private readonly IGraphCache _cache;
        private readonly FloorClassificationService _floors;
        private readonly UtilityNozzleRecommendationService _recommendations;

        public UtilityBalanceAnalysisService(
            IGraphCache cache,
            FloorClassificationService floors = null,
            UtilityNozzleRecommendationService recommendations = null)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
            _floors = floors ?? new FloorClassificationService();
            _recommendations = recommendations ?? new UtilityNozzleRecommendationService(cache);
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

            var reserved = new Dictionary<Guid, double>();
            var utilRows = new List<WorkbenchUtilityRow>();
            var deficits = new List<WorkbenchDeficitItem>();

            foreach (var kv in demand.DemandByFloorUt.OrderBy(x => x.Value.FloorId).ThenBy(x => x.Value.Utility))
            {
                var bucket = kv.Value;
                string key = WorkbenchAnalysisSupport.FloorUtKey(bucket.FloorId, bucket.Utility);
                List<WorkbenchSparePoint> spares;
                if (!supply.SpareByFloorUt.TryGetValue(key, out spares) || spares == null)
                    spares = new List<WorkbenchSparePoint>();
                double spareSum = spares.Sum(s => s.CapacitySlpm);
                double connected;
                supply.ConnectedSlpmByFloorUt.TryGetValue(key, out connected);

                double margin = spareSum - bucket.DemandSlpm;
                double deficit = margin < 0 ? -margin : 0;
                var status = WorkbenchAnalysisSupport.ClassifyStatus(
                    bucket.DemandSlpm, spareSum, _floors.WarningMarginRatio, hasSlpmData: true);

                var row = new WorkbenchUtilityRow
                {
                    Utility = bucket.Utility,
                    FloorId = bucket.FloorId,
                    EquipmentCount = bucket.EquipmentIds.Count,
                    DemandSlpm = WorkbenchAnalysisSupport.Round(bucket.DemandSlpm),
                    LocalConnectedSlpm = WorkbenchAnalysisSupport.Round(connected),
                    LocalSpareSlpm = WorkbenchAnalysisSupport.Round(spareSum),
                    RemainingSpareSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, spareSum)),
                    DeficitSlpm = WorkbenchAnalysisSupport.Round(deficit),
                    MarginSlpm = WorkbenchAnalysisSupport.Round(margin),
                    Status = status,
                    StatusText = WorkbenchAnalysisSupport.StatusText(status),
                    SpareCandidateCount = spares.Count
                };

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

                var recs = _recommendations.Rank(
                    seedEq, seedPoc, request, bucket, spares, reserved, utMap, radiusMm);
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

            var floorIds = _floors.Config.Bands.Select(b => b.Id).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
            foreach (string floorId in floorIds)
            {
                var floorUtils = utilRows.Where(u => string.Equals(u.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                var floorEquip = report.Equipment.Where(e => string.Equals(e.FloorId, floorId, StringComparison.OrdinalIgnoreCase)).ToList();
                double demandSum = floorUtils.Sum(u => u.DemandSlpm);
                double spareSum = floorUtils.Sum(u => u.LocalSpareSlpm);
                double connSum = floorUtils.Sum(u => u.LocalConnectedSlpm);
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
                var st = demandSum <= 0 && spareSum <= 0 && floorEquip.Count == 0
                    ? WorkbenchSupplyStatus.DataInsufficient
                    : WorkbenchAnalysisSupport.ClassifyStatus(demandSum, spareSum, _floors.WarningMarginRatio, true);
                report.Floors.Add(new WorkbenchFloorSummary
                {
                    FloorId = floorId,
                    EquipmentCount = floorEquip.Count,
                    DemandSlpm = WorkbenchAnalysisSupport.Round(demandSum),
                    LocalSpareSlpm = WorkbenchAnalysisSupport.Round(spareSum),
                    LocalConnectedSlpm = WorkbenchAnalysisSupport.Round(connSum),
                    MarginSlpm = WorkbenchAnalysisSupport.Round(floorMargin),
                    UtilizationRatio = spareSum > 0 ? WorkbenchAnalysisSupport.Round(demandSum / spareSum) : (demandSum > 0 ? 9.99 : 0),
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
            report.DeficitUtilityCount = report.Deficits.Count(d => d.DeficitSlpm > 0);
            report.OverallStatus = WorkbenchAnalysisSupport.ClassifyStatus(
                report.TotalDemandSlpm, report.LocalSpareSlpm, _floors.WarningMarginRatio, true);
            if (report.Warnings.Any(w => w.StartsWith("SLPM_TABLE_MISS", StringComparison.Ordinal))
                && report.TotalDemandSlpm <= 0 && report.LocalSpareSlpm <= 0)
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
            report.OverallStatusText = WorkbenchAnalysisSupport.StatusText(report.OverallStatus);
        }
    }
}
