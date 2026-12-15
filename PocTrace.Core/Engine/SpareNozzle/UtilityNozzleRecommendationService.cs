using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Top-N spare 추천. UT 매핑(BIM↔5D)·BDI·SizeCapacity·반경 규칙을 Matching과 동일하게 재사용.
    /// 층 키 일치만으로 후보를 제한하지 않는다(호출측이 전층 UT호환 spare를 넘김).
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

            var scored = new List<Tuple<int, WorkbenchSparePoint, double, double, int, bool, bool, List<string>>>();
            foreach (var sp in spares)
            {
                if (sp == null || sp.Poc == null || sp.Owner == null)
                    continue;
                if (!SpareNozzleRules.UtNamesMatch(
                        seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    continue;

                double dist = SpareNozzleRules.Distance3D(ex, ey, ez, sp.Poc.PosX, sp.Poc.PosY, sp.Poc.PosZ);
                bool bdi = SpareNozzleRules.IsBdiConstructionMatch(seedEq.ConstructionCode, sp.Poc.BimDesignInfo);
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
                    why.Add("Other floor");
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

                scored.Add(Tuple.Create(score, sp, dist, remaining, slotsLeft, bdi, capacityVerified, why));
            }

            scored = scored
                .OrderByDescending(t => t.Item6) // BDI first
                .ThenByDescending(t => t.Item1)
                .ThenBy(t => t.Item3)
                .ThenBy(t => t.Item2.Poc.InstanceId)
                .Take(Math.Max(1, take))
                .ToList();

            int rank = 1;
            foreach (var t in scored)
            {
                var sp = t.Item2;
                double takeSlpm = t.Item7 && t.Item4 > 0
                    ? Math.Min(t.Item4, need > 0 ? need : t.Item4)
                    : 0;
                if (t.Item7)
                    reservedSlpm[sp.Poc.InstanceId] = Math.Max(0, t.Item4 - takeSlpm);
                reservedSlots[sp.Poc.InstanceId] = Math.Max(0, t.Item5 - 1);

                string status = !t.Item7
                    ? "CAPACITY NOT VERIFIED"
                    : (need > 0 && t.Item4 + 1e-9 < need ? "Capacity Warning" : "Suitable");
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
                    CapacitySlpm = WorkbenchAnalysisSupport.Round(sp.CapacitySlpm),
                    RequiredSlpm = WorkbenchAnalysisSupport.Round(need),
                    RemainingAfterAllocSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, t.Item4 - takeSlpm)),
                    NozzleSize = sp.Poc.Size,
                    EquipSize = seedPoc.Size,
                    BdiMatched = t.Item6,
                    CapacityVerified = t.Item7,
                    CapacityNote = t.Item7 ? "Size→SLPM" : "SizeCapacity only",
                    Status = status,
                    Score = t.Item1,
                    Why = t.Item8,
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
