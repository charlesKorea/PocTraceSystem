using System;
using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>Phase 2–6 서비스 간 공유 버킷·헬퍼. Matching 규칙과 무관.</summary>
    public static class WorkbenchAnalysisSupport
    {
        public static string FloorUtKey(string floor, string ut)
        {
            return (floor ?? "UNKNOWN") + "|" + (ut ?? "");
        }

        public static double Round(double v)
        {
            return Math.Round(v, 3);
        }

        public static WorkbenchSupplyStatus ClassifyStatus(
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

        public static string StatusText(WorkbenchSupplyStatus status)
        {
            switch (status)
            {
                case WorkbenchSupplyStatus.Sufficient: return "SUFFICIENT";
                case WorkbenchSupplyStatus.Warning: return "WARNING";
                case WorkbenchSupplyStatus.Deficit: return "DEFICIT";
                default: return "DATA INSUFFICIENT";
            }
        }
    }

    public sealed class WorkbenchDemandBucket
    {
        public string FloorId;
        public string Utility;
        public double DemandSlpm;
        public bool UncertainFloor;
        public HashSet<Guid> EquipmentIds = new HashSet<Guid>();
    }

    public sealed class WorkbenchSparePoint
    {
        public PocData Poc;
        public NodeInfo Owner;
        public string FloorId;
        public bool FloorUncertain;
        public double CapacitySlpm;
    }

    public sealed class WorkbenchDemandResult
    {
        public Dictionary<string, WorkbenchDemandBucket> DemandByFloorUt { get; set; }
            = new Dictionary<string, WorkbenchDemandBucket>(StringComparer.OrdinalIgnoreCase);
        public List<WorkbenchEquipmentItem> Equipment { get; set; } = new List<WorkbenchEquipmentItem>();
        public List<WorkbenchMapPoint> MapPoints { get; set; } = new List<WorkbenchMapPoint>();
        public List<string> Warnings { get; set; } = new List<string>();
        public bool EquipFloorUncertain { get; set; }
    }

    public sealed class WorkbenchSupplyInventory
    {
        public Dictionary<string, List<WorkbenchSparePoint>> SpareByFloorUt { get; set; }
            = new Dictionary<string, List<WorkbenchSparePoint>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> ConnectedSlpmByFloorUt { get; set; }
            = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public List<WorkbenchMapPoint> MapPoints { get; set; } = new List<WorkbenchMapPoint>();
    }
}
