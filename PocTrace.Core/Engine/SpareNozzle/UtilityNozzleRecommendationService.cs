using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Top-N spare 추천. UT 매핑(BIM↔5D)·BDI·SizeCapacity·반경 규칙을 Matching과 동일하게 재사용.
    /// 다른 설비 Construction-code(BDI)가 붙은 노즐은 제외.
    /// 층: 동일층 필수 아님. 1F↔3F만 맵핑 불가.
    /// </summary>
    public sealed class UtilityNozzleRecommendationService
    {
        private readonly IGraphCache _cache;

        public UtilityNozzleRecommendationService(IGraphCache cache)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
        }

        /// <summary>
        /// .NET Framework Tuple.Create(8 args)는 T8이 Item8이 아니라 Rest(중첩)라 CS1503/CS1061이 난다.
        /// 8필드 이상은 명시 클래스를 쓴다.
        /// </summary>
        private sealed class ScoredSpare
        {
            public int Score;
            public WorkbenchSparePoint Spare;
            public double DistanceMm;
            public double RemainingSlpm;
            public int SlotsLeft;
            public bool BdiMatched;
            public bool CapacityVerified;
            public List<string> Why;
        }

        public List<WorkbenchRecommendation> Rank(
            NodeInfo seedEq,
            PocData seedPoc,
            UtilityWorkbenchRequest request,
            WorkbenchDemandBucket bucket,
            List<WorkbenchSparePoint> spares,
            Dictionary<Guid, double> reservedSlpm,
            Dictionary<Guid, int> reservedSlots,
            Dictionary<string, Dictionary<string, string>> utMap,
            double radiusMm,
            int take = 3,
            bool preferBdiOnly = false)
        {
            var result = new List<WorkbenchRecommendation>();
            if (seedEq == null || seedPoc == null || spares == null || spares.Count == 0)
                return result;
            if (request == null || bucket == null)
                return result;

            double ex = seedPoc.PosX + request.OffsetX;
            double ey = seedPoc.PosY + request.OffsetY;
            double ez = seedPoc.PosZ + request.OffsetZ;
            double need = Math.Max(0, bucket.DemandSlpm);
            string seedCode = (seedEq.ConstructionCode ?? "").Trim();

            var scored = new List<ScoredSpare>();
            foreach (var sp in spares)
            {
                if (sp == null || sp.Poc == null || sp.Owner == null)
                    continue;
                if (!SpareNozzleRules.UtNamesMatch(
                        seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    continue;
                // 동일층 필수 아님. 1F↔3F만 제외.
                if (!FloorBandConfig.AreFloorsMappable(sp.FloorId, bucket.FloorId))
                    continue;

                string nozzleBdi = (sp.Poc.BimDesignInfo ?? "").Trim();
                bool bdi = SpareNozzleRules.IsBdiConstructionMatch(seedEq.ConstructionCode, sp.Poc.BimDesignInfo);
                // 다른 설비 Construction-code가 노즐 BDI로 붙어 있으면 추천 제외
                if (nozzleBdi.Length > 0 && !bdi)
                    continue;

                double dist = SpareNozzleRules.Distance3D(ex, ey, ez, sp.Poc.PosX, sp.Poc.PosY, sp.Poc.PosZ);
                if (preferBdiOnly && !bdi)
                    continue;
                if (!bdi && dist > radiusMm)
                    continue;

                int slots = SpareNozzleRules.SizeCapacity(sp.Poc.Size, seedPoc.Size);
                int slotsLeft;
                if (!reservedSlots.TryGetValue(sp.Poc.InstanceId, out slotsLeft))
                    slotsLeft = slots;
                if (slotsLeft <= 0)
                    continue;

                double remaining;
                if (!reservedSlpm.TryGetValue(sp.Poc.InstanceId, out remaining))
                    remaining = sp.CapacitySlpm > 0 ? sp.CapacitySlpm : 0;
                bool capacityVerified = sp.CapacitySlpm > 0;
                // SLPM 미지정이어도 SizeCapacity>0 이면 Matching과 같이 후보 유지
                if (capacityVerified && remaining <= 0)
                    continue;

                var why = new List<string>();
                if (bdi) why.Add("BDI");
                why.Add("UT mapping / compatibility");
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    why.Add("Same floor");
                else
                    why.Add("Adjacent floor (1F↔3F blocked)");
                if (seedCode.Length > 0 && bdi) why.Add("Seed BDI only");
                if (slots > 0) why.Add("SizeCapacity=" + slots);
                if (!capacityVerified) why.Add("SLPM unknown");

                int score = SpareNozzleRules.ConnectionScore(dist, sp.Poc.Size, seedPoc.Size, sp.Poc.PosZ - ez);
                if (bdi) score += 25;
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    score += 10;
                if (!capacityVerified)
                    score -= 15;
                else if (need > 0 && remaining + 1e-9 < need)
                    score -= 8;
                if (score < 0) score = 0;
                if (score > 100) score = 100;

                scored.Add(new ScoredSpare
                {
                    Score = score,
                    Spare = sp,
                    DistanceMm = dist,
                    RemainingSlpm = remaining,
                    SlotsLeft = slotsLeft,
                    BdiMatched = bdi,
                    CapacityVerified = capacityVerified,
                    Why = why
                });
            }

            scored = scored
                .OrderByDescending(t => t.BdiMatched)
                .ThenByDescending(t => t.Score)
                .ThenBy(t => t.DistanceMm)
                .ThenBy(t => t.Spare.Poc.InstanceId)
                .Take(Math.Max(1, take))
                .ToList();

            int rank = 1;
            foreach (var t in scored)
            {
                var sp = t.Spare;
                double takeSlpm = t.CapacityVerified && t.RemainingSlpm > 0
                    ? Math.Min(t.RemainingSlpm, need > 0 ? need : t.RemainingSlpm)
                    : 0;
                if (t.CapacityVerified)
                    reservedSlpm[sp.Poc.InstanceId] = Math.Max(0, t.RemainingSlpm - takeSlpm);
                reservedSlots[sp.Poc.InstanceId] = Math.Max(0, t.SlotsLeft - 1);

                string status = !t.CapacityVerified
                    ? "CAPACITY NOT VERIFIED"
                    : (need > 0 && t.RemainingSlpm + 1e-9 < need ? "Capacity Warning" : "Suitable");
                result.Add(new WorkbenchRecommendation
                {
                    Rank = rank++,
                    NozzleTag = sp.Owner.Tag,
                    NozzleName = sp.Owner.Name,
                    NozzlePocId = sp.Poc.InstanceId,
                    NozzleOwnerId = sp.Owner.InstanceId,
                    NozzleBdi = (sp.Poc.BimDesignInfo ?? "").Trim(),
                    Utility = sp.Poc.UtilityName,
                    FloorId = sp.FloorId,
                    FloorUncertain = sp.FloorUncertain,
                    DistanceM = Math.Round(t.DistanceMm / 1000.0, 3),
                    FloorDeltaM = Math.Round(Math.Abs(sp.Poc.PosZ - ez) / 1000.0, 3),
                    CapacitySlpm = WorkbenchAnalysisSupport.Round(sp.CapacitySlpm),
                    RequiredSlpm = WorkbenchAnalysisSupport.Round(need),
                    RemainingAfterAllocSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, t.RemainingSlpm - takeSlpm)),
                    NozzleSize = sp.Poc.Size,
                    EquipSize = seedPoc.Size,
                    BdiMatched = t.BdiMatched,
                    CapacityVerified = t.CapacityVerified,
                    CapacityNote = t.CapacityVerified ? "Size→SLPM" : "SizeCapacity only",
                    Status = status,
                    Score = t.Score,
                    Why = t.Why,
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

        public List<WorkbenchSparePoint> CollectUtCompatibleSpares(
            string utility,
            WorkbenchSupplyInventory supply,
            Dictionary<string, Dictionary<string, string>> utMap)
        {
            var list = new List<WorkbenchSparePoint>();
            if (supply == null || supply.SpareByFloorUt == null)
                return list;
            foreach (var kv in supply.SpareByFloorUt)
            {
                if (kv.Value == null) continue;
                foreach (var sp in kv.Value)
                {
                    if (sp == null || sp.Poc == null) continue;
                    if (!SpareNozzleRules.UtNamesMatch(
                            utility, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                        continue;
                    list.Add(sp);
                }
            }
            return list;
        }
    }
}
