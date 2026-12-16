using System;
using System.Collections.Generic;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public enum WorkbenchSupplyStatus
    {
        Sufficient = 0,
        Warning = 1,
        Deficit = 2,
        DataInsufficient = 3
    }

    public sealed class UtilityWorkbenchRequest
    {
        public SpareLookupKind LookupKind { get; set; }
        public string Key { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double OffsetZ { get; set; }
        public double RadiusMm { get; set; } = SpareNozzleRules.DefaultRadiusMm;
        public bool IncludePartialTagMatch { get; set; } = true;
    }

    public sealed class UtilityWorkbenchReport
    {
        public string DbName { get; set; }
        public string InputKey { get; set; }
        public string LookupKind { get; set; }
        public DateTime AnalyzedUtc { get; set; }

        public string FloorSource { get; set; }
        public string FloorConfidence { get; set; }
        public string SupplyModelScope { get; set; }
        public string SupplyModelNote { get; set; }

        public int EquipmentCount { get; set; }
        public double TotalDemandSlpm { get; set; }
        public double LocalSpareSlpm { get; set; }
        public double LocalConnectedSlpm { get; set; }
        public double SupplyMarginSlpm { get; set; }
        public int DeficitUtilityCount { get; set; }
        /// <summary>할당된(배치) 노즐 POC 수.</summary>
        public int PlacedNozzleCount { get; set; }
        /// <summary>대안(추천)이 있는 할당 행 수.</summary>
        public int BetterNozzleCount { get; set; }
        /// <summary>층×UT 전부 Sufficient일 때만 Sufficient. 총합 여유와 무관.</summary>
        public WorkbenchSupplyStatus OverallStatus { get; set; }
        public string OverallStatusText { get; set; }
        /// <summary>층×UT 만족율 평균(가중: 수요 SLPM).</summary>
        public double OverallSatisfactionRatePct { get; set; }

        public List<WorkbenchEquipmentItem> Equipment { get; set; } = new List<WorkbenchEquipmentItem>();
        public List<WorkbenchFloorSummary> Floors { get; set; } = new List<WorkbenchFloorSummary>();
        public List<WorkbenchUtilityRow> Utilities { get; set; } = new List<WorkbenchUtilityRow>();
        public List<WorkbenchDeficitItem> Deficits { get; set; } = new List<WorkbenchDeficitItem>();
        public List<WorkbenchMapPoint> MapPoints { get; set; } = new List<WorkbenchMapPoint>();
        public List<WorkbenchDemandLine> DemandLines { get; set; } = new List<WorkbenchDemandLine>();
        public List<WorkbenchAssignmentRow> Assignments { get; set; } = new List<WorkbenchAssignmentRow>();
        public WorkbenchDataQuality DataQuality { get; set; } = new WorkbenchDataQuality();
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class WorkbenchDataQuality
    {
        public string FloorAssignment { get; set; } = "ESTIMATED";
        public string DemandConversion { get; set; } = "CONFIRMED";
        public string SpareCapacity { get; set; } = "ESTIMATED";
        public string SystemSupply { get; set; } = "UNAVAILABLE";
        public string DistanceKind { get; set; } = "ESTIMATED";
        public string Unit { get; set; } = "SLPM";
        public string SizeToSlpmSource { get; set; } = "SlpmTables.json";
        public List<string> Notes { get; set; } = new List<string>();
    }

    public sealed class WorkbenchMapPoint
    {
        public string Kind { get; set; }
        public string Id { get; set; }
        public string Label { get; set; }
        public string FloorId { get; set; }
        public string Utility { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double Slpm { get; set; }
        public string Status { get; set; }
    }

    public sealed class WorkbenchEquipmentItem
    {
        public Guid EquipmentId { get; set; }
        public string Tag { get; set; }
        public string Name { get; set; }
        public string ConstructionCode { get; set; }
        public string Sub1Name { get; set; }
        public string Sub2Name { get; set; }
        public string FloorId { get; set; }
        public bool FloorUncertain { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public int PocCount { get; set; }
        public double DemandSlpm { get; set; }
    }

    /// <summary>KPI Demand 클릭 시 Size→SLPM 산출 근거.</summary>
    public sealed class WorkbenchDemandLine
    {
        public Guid EquipmentId { get; set; }
        public string Tag { get; set; }
        public string ObjectName { get; set; }
        public string ConstructionCode { get; set; }
        public string FloorId { get; set; }
        public Guid EquipPocId { get; set; }
        public string EquipPocName { get; set; }
        public string Utility { get; set; }
        public double EquipSize { get; set; }
        public double DemandSlpm { get; set; }
        public string SlpmSource { get; set; }
        public bool SlpmTableMiss { get; set; }
    }

    /// <summary>층 균형·상세: 설비 Object Name ↔ POC ↔ 할당 노즐.</summary>
    public sealed class WorkbenchAssignmentRow
    {
        public Guid EquipmentId { get; set; }
        public string Tag { get; set; }
        public string ObjectName { get; set; }
        public string ConstructionCode { get; set; }
        public string FloorId { get; set; }
        public string Utility { get; set; }
        public Guid EquipPocId { get; set; }
        public string EquipPocName { get; set; }
        public double EquipSize { get; set; }
        public double EquipSlpm { get; set; }
        public Guid NozzlePocId { get; set; }
        public string NozzleTag { get; set; }
        public string NozzleName { get; set; }
        /// <summary>지정 노즐 POC UT. 설비 POC UT와 다를 수 있다.</summary>
        public string NozzleUtility { get; set; }
        public double NozzleSize { get; set; }
        public double NozzleSlpm { get; set; }
        public bool BdiMatched { get; set; }
        public Guid NozzleOwnerId { get; set; }
        public string NozzleBdi { get; set; }
        public string NozzleNumber { get; set; }
        public bool UtMapped { get; set; }
        public double DistanceM { get; set; }
        public int Score { get; set; }
        public int SizeCapacitySlots { get; set; }
        public string Status { get; set; }
        public List<WorkbenchRecommendation> Alternatives { get; set; } = new List<WorkbenchRecommendation>();
    }

    public sealed class WorkbenchFloorSummary
    {
        public string FloorId { get; set; }
        public int EquipmentCount { get; set; }
        public int PocCount { get; set; }
        public int UtCount { get; set; }
        public double DemandSlpm { get; set; }
        public double LocalSpareSlpm { get; set; }
        public double LocalConnectedSlpm { get; set; }
        public double MarginSlpm { get; set; }
        public double UtilizationRatio { get; set; }
        public double SatisfactionRatePct { get; set; }
        public double BdiSupplySlpm { get; set; }
        public double DeficitSupplySlpm { get; set; }
        public int BetterNozzleCount { get; set; }
        public int PlacedNozzleCount { get; set; }
        public int AffectedUtilityCount { get; set; }
        public WorkbenchSupplyStatus Status { get; set; }
        public string StatusText { get; set; }
        public bool HasUncertainFloorPoints { get; set; }
    }

    public sealed class WorkbenchUtilityRow
    {
        public string Utility { get; set; }
        public string FloorId { get; set; }
        public int EquipmentCount { get; set; }
        public int EquipPocCount { get; set; }
        public int PlacedNozzleCount { get; set; }
        /// <summary>해당 층×UT spare 중 BimDesignInfo(설비코드)가 있는 노즐 수.</summary>
        public int CodeTaggedNozzleCount { get; set; }
        /// <summary>해당 층·호환 UT 중 BDI 건설코드가 SPARE 인 노즐 수.</summary>
        public int SpareBdiNozzleCount { get; set; }
        /// <summary>설비 POC UT에 대한 Mapping UT (호환·alias, 쉼표).</summary>
        public string MappedUtilities { get; set; }
        public double DemandSlpm { get; set; }
        public double LocalConnectedSlpm { get; set; }
        public double LocalSpareSlpm { get; set; }
        public double RemainingSpareSlpm { get; set; }
        public double DeficitSlpm { get; set; }
        public double MarginSlpm { get; set; }
        /// <summary>BDI+UT매핑 기준 수요 대비 할당 가능 비율 0–100. 상태·층 만족율은 이 값.</summary>
        public double SatisfactionRatePct { get; set; }
        public double BdiEligibleSlpm { get; set; }
        /// <summary>맵핑된 노즐 공급 SLPM 합(BDI·RADIUS). 지정노즐 표의 노즐 SLPM.</summary>
        public double AssignedNozzleSlpm { get; set; }
        /// <summary>AssignedNozzleSlpm / 수요. 지정노즐 표의 만족율.</summary>
        public double AssignedSatPct { get; set; }
        public WorkbenchSupplyStatus Status { get; set; }
        public string StatusText { get; set; }
        public int SpareCandidateCount { get; set; }
        public List<WorkbenchRecommendation> Recommendations { get; set; } = new List<WorkbenchRecommendation>();
    }

    public sealed class WorkbenchDeficitItem
    {
        public string FloorId { get; set; }
        public string Utility { get; set; }
        public double DemandSlpm { get; set; }
        public double AvailableSpareSlpm { get; set; }
        public double DeficitSlpm { get; set; }
        public double SatisfactionRatePct { get; set; }
        public int AffectedEquipmentCount { get; set; }
        public int PotentialSpareCount { get; set; }
        public string RecommendationStatus { get; set; }
        public List<WorkbenchRecommendation> Recommendations { get; set; } = new List<WorkbenchRecommendation>();
    }

    public sealed class WorkbenchRecommendation
    {
        public int Rank { get; set; }
        public string NozzleTag { get; set; }
        public string NozzleName { get; set; }
        public Guid NozzlePocId { get; set; }
        public Guid NozzleOwnerId { get; set; }
        public string NozzleBdi { get; set; }
        public string Utility { get; set; }
        public string FloorId { get; set; }
        public bool FloorUncertain { get; set; }
        public double DistanceM { get; set; }
        public double FloorDeltaM { get; set; }
        public double CapacitySlpm { get; set; }
        public double RequiredSlpm { get; set; }
        public double RemainingAfterAllocSlpm { get; set; }
        public double NozzleSize { get; set; }
        public double EquipSize { get; set; }
        public bool BdiMatched { get; set; }
        public bool CapacityVerified { get; set; }
        public string CapacityNote { get; set; }
        public string Status { get; set; }
        public int Score { get; set; }
        public List<string> Why { get; set; } = new List<string>();
        public string DistanceKind { get; set; }
        public double NozzleX { get; set; }
        public double NozzleY { get; set; }
        public double NozzleZ { get; set; }
        public double EquipX { get; set; }
        public double EquipY { get; set; }
        public double EquipZ { get; set; }
    }
}
