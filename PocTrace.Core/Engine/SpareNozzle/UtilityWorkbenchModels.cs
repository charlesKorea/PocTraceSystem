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
        public WorkbenchSupplyStatus OverallStatus { get; set; }
        public string OverallStatusText { get; set; }

        public List<WorkbenchEquipmentItem> Equipment { get; set; } = new List<WorkbenchEquipmentItem>();
        public List<WorkbenchFloorSummary> Floors { get; set; } = new List<WorkbenchFloorSummary>();
        public List<WorkbenchUtilityRow> Utilities { get; set; } = new List<WorkbenchUtilityRow>();
        public List<WorkbenchDeficitItem> Deficits { get; set; } = new List<WorkbenchDeficitItem>();
        /// <summary>2D floor map용 포인트 (한 번 스캔 결과 재사용).</summary>
        public List<WorkbenchMapPoint> MapPoints { get; set; } = new List<WorkbenchMapPoint>();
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
        public string FloorId { get; set; }
        public bool FloorUncertain { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public int PocCount { get; set; }
        public double DemandSlpm { get; set; }
    }

    public sealed class WorkbenchFloorSummary
    {
        public string FloorId { get; set; }
        public int EquipmentCount { get; set; }
        public double DemandSlpm { get; set; }
        public double LocalSpareSlpm { get; set; }
        public double LocalConnectedSlpm { get; set; }
        public double MarginSlpm { get; set; }
        public double UtilizationRatio { get; set; }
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
        public double DemandSlpm { get; set; }
        public double LocalConnectedSlpm { get; set; }
        public double LocalSpareSlpm { get; set; }
        public double RemainingSpareSlpm { get; set; }
        public double DeficitSlpm { get; set; }
        public double MarginSlpm { get; set; }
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
        public string Utility { get; set; }
        public string FloorId { get; set; }
        public bool FloorUncertain { get; set; }
        public double DistanceM { get; set; }
        public double FloorDeltaM { get; set; }
        public double CapacitySlpm { get; set; }
        public double RequiredSlpm { get; set; }
        public double RemainingAfterAllocSlpm { get; set; }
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
