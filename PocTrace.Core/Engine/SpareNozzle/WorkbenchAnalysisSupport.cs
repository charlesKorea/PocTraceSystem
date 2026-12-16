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

        /// <summary>화면·엑셀에 보이는 할당 상태. 내부 값은 RADIUS를 유지한다.</summary>
        public static string AssignStatusLabel(string status)
        {
            if (string.Equals(status, "RADIUS", StringComparison.OrdinalIgnoreCase))
                return "Use Better";
            return status ?? "";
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

        /// <summary>전체 SUFFICIENT = 수요 있는 층×UT가 모두 Sufficient. 총합 여유만으로 판정하지 않음.</summary>
        public static WorkbenchSupplyStatus ClassifyOverallFromUtRows(IList<WorkbenchUtilityRow> rows)
        {
            if (rows == null || rows.Count == 0)
                return WorkbenchSupplyStatus.DataInsufficient;
            var active = new List<WorkbenchUtilityRow>();
            foreach (var r in rows)
            {
                if (r == null) continue;
                if (r.DemandSlpm > 0 || r.LocalSpareSlpm > 0)
                    active.Add(r);
            }
            if (active.Count == 0)
                return WorkbenchSupplyStatus.DataInsufficient;
            bool anyDeficit = false;
            bool anyWarn = false;
            bool anyInsuff = false;
            bool anyOk = false;
            foreach (var r in active)
            {
                if (r.Status == WorkbenchSupplyStatus.Deficit) anyDeficit = true;
                else if (r.Status == WorkbenchSupplyStatus.Warning) anyWarn = true;
                else if (r.Status == WorkbenchSupplyStatus.DataInsufficient) anyInsuff = true;
                else if (r.Status == WorkbenchSupplyStatus.Sufficient) anyOk = true;
            }
            if (anyDeficit) return WorkbenchSupplyStatus.Deficit;
            if (anyWarn) return WorkbenchSupplyStatus.Warning;
            if (anyInsuff && !anyOk) return WorkbenchSupplyStatus.DataInsufficient;
            if (anyInsuff) return WorkbenchSupplyStatus.Warning;
            return WorkbenchSupplyStatus.Sufficient;
        }

        public static double EffectiveSpareSlpm(WorkbenchSparePoint sp, double equipPocSize)
        {
            if (sp == null) return 0;
            if (sp.CapacitySlpm > 0) return sp.CapacitySlpm;
            int slots = SpareNozzleRules.SizeCapacity(sp.Poc != null ? sp.Poc.Size : 0, equipPocSize);
            return slots > 0 ? 0 : 0; // SLPM 미지정이면 0, SizeCapacity는 할당 가능 여부만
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
        public List<WorkbenchDemandLine> DemandLines { get; set; } = new List<WorkbenchDemandLine>();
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
