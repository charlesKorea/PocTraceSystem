using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Utility Intelligence Workbench 오케스트레이터 (Phase 2–6 façade).
    /// Equipment / Floor / Demand / Supply / Balance / Recommend 서비스를 조합한다.
    /// NearestSpareNozzleMatcher 규칙을 교체하지 않으며, 공급은 local nozzle capacity만 주장한다.
    /// </summary>
    public sealed class UtilityWorkbenchAnalyzer
    {
        private readonly IGraphCache _cache;
        private readonly EquipmentDiscoveryService _equipment;
        private readonly FloorClassificationService _floors;
        private readonly UtilityDemandAnalysisService _demand;
        private readonly UtilitySupplyAnalysisService _supply;
        private readonly UtilityBalanceAnalysisService _balance;

        public UtilityWorkbenchAnalyzer(IGraphCache cache)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
            _floors = new FloorClassificationService();
            _equipment = new EquipmentDiscoveryService(cache);
            _demand = new UtilityDemandAnalysisService(cache, _floors);
            _supply = new UtilitySupplyAnalysisService(cache, _floors);
            _balance = new UtilityBalanceAnalysisService(
                cache, _floors, new UtilityNozzleRecommendationService(cache));
        }

        public UtilityWorkbenchReport Analyze(UtilityWorkbenchRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var report = new UtilityWorkbenchReport
            {
                DbName = _cache.DbName,
                InputKey = request.Key,
                LookupKind = request.LookupKind.ToString(),
                AnalyzedUtc = DateTime.UtcNow,
                FloorSource = _floors.Source,
                FloorConfidence = _floors.Confidence,
                SupplyModelScope = "LOCAL_NOZZLE_CAPACITY",
                SupplyModelNote =
                    "Available supply = local unconnected spare nozzle SLPM (Size→SLPM). " +
                    "Verified upstream/system pipe capacity is not available → not claimed."
            };

            if (string.IsNullOrWhiteSpace(request.Key))
            {
                report.Warnings.Add("EMPTY_KEY");
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
                report.OverallStatusText = WorkbenchAnalysisSupport.StatusText(report.OverallStatus);
                return report;
            }

            var group = _equipment.ResolveGroup(request);
            if (group.Count == 0)
            {
                report.EquipmentCount = 0;
                report.Warnings.Add("EQUIPMENT_NOT_FOUND");
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
                report.OverallStatusText = WorkbenchAnalysisSupport.StatusText(report.OverallStatus);
                return report;
            }

            var utMap = SpareNozzleRules.ResolveUtMap(_cache);
            double radius = SpareNozzleRules.ClampRadiusMm(request.RadiusMm);

            var demand = _demand.Analyze(group, request);
            // Matching POC 0건 설비는 Demand에서 제외됨 → 설비수·표는 이 목록 기준
            report.Equipment = demand.Equipment;
            report.EquipmentCount = demand.Equipment != null ? demand.Equipment.Count : 0;
            report.DemandLines = demand.DemandLines;
            report.MapPoints.AddRange(demand.MapPoints);
            report.Warnings.AddRange(demand.Warnings);
            if (report.EquipmentCount == 0)
            {
                report.Warnings.Add("EQUIPMENT_NO_MATCHING_POC");
                report.OverallStatus = WorkbenchSupplyStatus.DataInsufficient;
                report.OverallStatusText = WorkbenchAnalysisSupport.StatusText(report.OverallStatus);
                return report;
            }

            var supply = _supply.Build();
            report.MapPoints.AddRange(supply.MapPoints);

            // 할당·균형도 Matching POC 있는 설비만
            var activeIds = new HashSet<Guid>(report.Equipment.Select(e => e.EquipmentId));
            var activeGroup = group.Where(e => e != null && activeIds.Contains(e.InstanceId)).ToList();
            _balance.Populate(report, request, activeGroup, demand, supply, utMap, radius);

            if (string.Equals(_floors.Confidence, "estimated", StringComparison.OrdinalIgnoreCase))
                report.Warnings.Add("FLOOR_CLASSIFICATION_ESTIMATED_Z_BAND");
            report.Warnings.Add("SUPPLY_SCOPE_LOCAL_NOZZLE_NOT_SYSTEM");
            report.Warnings.Add("OVERALL_STATUS_REQUIRES_ALL_FLOOR_UT_BDI");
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
                    "NOTE_FLOOR_Z_BAND",
                    "NOTE_OVERALL_BDI",
                    "NOTE_UT_COMPAT",
                    "NOTE_FIND_ALT_FLOOR",
                    "NOTE_DISTANCE_3D",
                    "NOTE_READONLY"
                }
            };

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
    }
}
