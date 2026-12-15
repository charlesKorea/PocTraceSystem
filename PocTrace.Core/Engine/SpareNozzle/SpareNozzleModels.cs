using System;
using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    public enum SpareLookupKind
    {
        Tag = 0,
        ConstructionCode = 1
    }

    public enum SpareMatchStatus
    {
        Matched = 0,
        Skipped = 1,
        Unmatched = 2
    }

    public sealed class SpareNozzleMatchRequest
    {
        public SpareLookupKind LookupKind { get; set; }
        public string Key { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double OffsetZ { get; set; }
        public double RadiusMm { get; set; } = SpareNozzleRules.DefaultRadiusMm;
        public bool IncludePartialTagMatch { get; set; } = true;
    }

    public sealed class SpareNozzleMatchReport
    {
        public string DbName { get; set; }
        public string InputKey { get; set; }
        public string LookupKind { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double OffsetZ { get; set; }
        public double RadiusMm { get; set; }
        public int EquipmentCount { get; set; }
        public int MatchedCount { get; set; }
        public int SkippedCount { get; set; }
        public int UnmatchedCount { get; set; }
        public int SlaExceededCount { get; set; }
        public int FlowNgCount { get; set; }
        public int BetterAltCount { get; set; }
        public List<SpareNozzleMatchRow> Rows { get; set; } = new List<SpareNozzleMatchRow>();
        public List<string> Warnings { get; set; } = new List<string>();
        public List<SpaceZone> Spaces { get; set; } = new List<SpaceZone>();
    }

    public sealed class SpareNozzleMatchRow
    {
        public SpareMatchStatus Status { get; set; }
        public string StatusText { get; set; }
        public string StatusTextKo { get; set; }
        public string ExcludeReason { get; set; }
        public string ExcludeReasonKo { get; set; }
        public Guid EquipmentId { get; set; }
        public long EquipmentNumericId { get; set; }
        public string EquipmentTag { get; set; }
        public string EquipmentName { get; set; }
        public string ConstructionCode { get; set; }
        public string Sub1Name { get; set; }
        public string Sub2Name { get; set; }
        public Guid EquipPocId { get; set; }
        public string EquipPocName { get; set; }
        public string UtilityName { get; set; }
        public string UtilityGroupName { get; set; }
        /// <summary>UTILITY_ID (utcompat 이름 역조회). 없으면 Empty.</summary>
        public Guid UtilityId { get; set; }
        /// <summary>미매칭 시 UtMapping·호환 UT 이름 목록.</summary>
        public string MappedUtilityNames { get; set; }
        /// <summary>미매칭 시 호환 UT GUID 목록(쉼표).</summary>
        public string MappedUtilityIds { get; set; }
        public double EquipSize { get; set; }
        public double EquipX { get; set; }
        public double EquipY { get; set; }
        public double EquipZ { get; set; }
        public double EquipNodeX { get; set; }
        public double EquipNodeY { get; set; }
        public double EquipNodeZ { get; set; }
        public Guid NozzleNodeId { get; set; }
        public long NozzleNumericId { get; set; }
        public string NozzleTag { get; set; }
        public string NozzleName { get; set; }
        public Guid NozzlePocId { get; set; }
        public string NozzleConnTag { get; set; }
        public double NozzleSize { get; set; }
        public double NozzleX { get; set; }
        public double NozzleY { get; set; }
        public double NozzleZ { get; set; }
        public double DistanceMm { get; set; }
        public double DistanceM { get; set; }
        public int Score { get; set; }
        public bool SlaExceeded { get; set; }
        public int CapacitySlots { get; set; }
        public int CapacityUsedAfter { get; set; }
        public bool GrayExcluded { get; set; }
        /// <summary>POC BIM_DESIGN_INFO 건설코드가 설비 건설코드와 일치.</summary>
        public bool BdiMatched { get; set; }
        /// <summary>매칭 노즐 POC의 BIM_DESIGN_INFO 전체 값.</summary>
        public string NozzleBdiConstructionCode { get; set; }

        /// <summary>BDI 매칭보다 가까운 동일 UT 미사용 spare 후보가 있으면 true.</summary>
        public bool BetterAltAvailable { get; set; }
        public string BetterAltNozzleName { get; set; }
        public string BetterAltNozzleTag { get; set; }
        public Guid BetterAltNozzlePocId { get; set; }
        public long BetterAltNozzleNumericId { get; set; }
        public double BetterAltNozzleSize { get; set; }
        public double BetterAltDistanceMm { get; set; }
        public double BetterAltDistanceM { get; set; }
        public string BetterAltNozzleBdi { get; set; }

        public double EquipSlpm { get; set; } = -1;
        public double NozzleSlpm { get; set; } = -1;
        public double FlowMargin { get; set; }
        /// <summary>설비 SLPM &gt; 노즐 SLPM × margin.</summary>
        public bool FlowNg { get; set; }
    }

    public sealed class SpareEquipmentPreview
    {
        public string DbName { get; set; }
        public string InputKey { get; set; }
        public string LookupKind { get; set; }
        public int EquipmentCount { get; set; }
        public List<SpareEquipmentPreviewItem> Equipment { get; set; } = new List<SpareEquipmentPreviewItem>();
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class SpareEquipmentPreviewItem
    {
        public Guid EquipmentId { get; set; }
        public long NumericId { get; set; }
        public string Tag { get; set; }
        public string Name { get; set; }
        public string ConstructionCode { get; set; }
        public string Sub1Name { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public bool IsMainSub1 { get; set; }
        public List<SparePocPreview> Pocs { get; set; } = new List<SparePocPreview>();
        public SparePocPreview DefaultPoc { get; set; }
    }

    public sealed class SparePocPreview
    {
        public Guid PocId { get; set; }
        public string PocName { get; set; }
        public string UtilityName { get; set; }
        public string UtilityGroupName { get; set; }
        public double Size { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public bool ExcludedUtGroup { get; set; }
    }

    public sealed class SpareHeatmapReport
    {
        public string DbName { get; set; }
        public double TileMm { get; set; }
        public int EmptyNozzlePocCount { get; set; }
        public int TileCount { get; set; }
        public int MinTx { get; set; }
        public int MaxTx { get; set; }
        public int MinTy { get; set; }
        public int MaxTy { get; set; }
        public int MaxNozzleCount { get; set; }
        public double MaxCapacitySizeSum { get; set; }
        public List<SpareHeatmapTile> Tiles { get; set; } = new List<SpareHeatmapTile>();
        public List<SpareHeatmapNozzleDetail> Nozzles { get; set; } = new List<SpareHeatmapNozzleDetail>();
        public List<SpareHeatmapUtSummary> ByUtility { get; set; } = new List<SpareHeatmapUtSummary>();
        public List<SpareHeatmapUtSummary> ByUtilityGroup { get; set; } = new List<SpareHeatmapUtSummary>();
        public List<string> UtilityNames { get; set; } = new List<string>();
        public List<string> UtilityGroupNames { get; set; } = new List<string>();
        public List<SpaceZone> Spaces { get; set; } = new List<SpaceZone>();
    }

    public sealed class SpareHeatmapTile
    {
        public int Tx { get; set; }
        public int Ty { get; set; }
        public double CenterX { get; set; }
        public double CenterY { get; set; }
        public string UtilityName { get; set; }
        public string UtilityGroupName { get; set; }
        public int NozzleCount { get; set; }
        public double CapacitySizeSum { get; set; }
    }

    /// <summary>Hitmap 타일 클릭 팝업용 노즐 POC 상세.</summary>
    public sealed class SpareHeatmapNozzleDetail
    {
        public int Tx { get; set; }
        public int Ty { get; set; }
        public Guid InstanceId { get; set; }
        public Guid OwnerId { get; set; }
        public string Name { get; set; }
        public string Tag { get; set; }
        public string PocName { get; set; }
        public string UtilityName { get; set; }
        public string UtilityGroupName { get; set; }
        public string BimDesignInfo { get; set; }
        public double Size { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
    }

    public sealed class SpareHeatmapUtSummary
    {
        public string UtilityName { get; set; }
        public string UtilityGroupName { get; set; }
        public int NozzleCount { get; set; }
        public double CapacitySizeSum { get; set; }
    }

    public sealed class SpareFilterMeta
    {
        public string DbName { get; set; }
        public List<string> UtilityGroupNames { get; set; } = new List<string>();
        /// <summary>선택한 UT Group 안의 UT 목록(단일 선택용).</summary>
        public List<string> UtilityNames { get; set; } = new List<string>();
        /// <summary>UT Group → UT 목록.</summary>
        public Dictionary<string, List<string>> UtilitiesByGroup { get; set; }
            = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public List<SpaceZone> Spaces { get; set; } = new List<SpaceZone>();
    }
}
