using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 6: Top-3 spare 추천. SpareNozzleRules / ConnectionScore 재사용.
    /// 시나리오 내 용량 예약만 하며 DB에 쓰지 않는다.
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
            Dictionary<Guid, double> reserved,
            Dictionary<string, Dictionary<string, string>> utMap,
            double radiusMm)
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

            var scored = new List<Tuple<int, WorkbenchSparePoint, double, double, bool, List<string>>>();
            foreach (var sp in spares)
            {
                if (!SpareNozzleRules.UtNamesMatch(
                        seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    continue;

                double dist = SpareNozzleRules.Distance3D(ex, ey, ez, sp.Poc.PosX, sp.Poc.PosY, sp.Poc.PosZ);
                bool bdi = SpareNozzleRules.IsBdiConstructionMatch(seedEq.ConstructionCode, sp.Poc.BimDesignInfo);
                if (!bdi && dist > radiusMm)
                    continue;

                double remaining;
                if (!reserved.TryGetValue(sp.Poc.InstanceId, out remaining))
                    remaining = sp.CapacitySlpm;
                if (remaining <= 0)
                    continue;

                bool capacityOk = remaining + 1e-9 >= Math.Min(need, sp.CapacitySlpm) || remaining > 0;
                bool capacityVerified = sp.CapacitySlpm > 0;
                var why = new List<string>();
                if (bdi) why.Add("BDI construction match");
                if (SpareNozzleRules.UtNamesMatch(seedPoc.UtilityName, sp.Poc.UtilityName, utMap, _cache.CompatibleUtilityNames))
                    why.Add("Utility compatibility");
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    why.Add("Same floor band");
                else
                    why.Add("Different floor band");
                why.Add("3D straight-line distance (not pipe route)");

                int score = SpareNozzleRules.ConnectionScore(dist, sp.Poc.Size, seedPoc.Size, sp.Poc.PosZ - ez);
                if (bdi) score += 15;
                if (string.Equals(sp.FloorId, bucket.FloorId, StringComparison.OrdinalIgnoreCase))
                    score += 10;
                if (!capacityVerified)
                    score -= 20;
                else if (remaining + 1e-9 < need)
                    score -= 10;
                if (score < 0) score = 0;
                if (score > 100) score = 100;

                if (capacityVerified && remaining <= 0)
                    continue;

                scored.Add(Tuple.Create(score, sp, dist, remaining, capacityOk && capacityVerified, why));
            }

            scored = scored
                .OrderByDescending(t => t.Item1)
                .ThenBy(t => t.Item3)
                .ThenBy(t => t.Item2.Poc.InstanceId)
                .Take(3)
                .ToList();

            int rank = 1;
            foreach (var t in scored)
            {
                var sp = t.Item2;
                double take = Math.Min(t.Item4, need > 0 ? need : t.Item4);
                reserved[sp.Poc.InstanceId] = Math.Max(0, t.Item4 - take);
                string status = !t.Item5
                    ? "CAPACITY NOT VERIFIED"
                    : (t.Item4 + 1e-9 < need ? "Capacity Warning" : "Suitable");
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
                    RemainingAfterAllocSlpm = WorkbenchAnalysisSupport.Round(Math.Max(0, t.Item4 - take)),
                    CapacityVerified = t.Item5,
                    CapacityNote = t.Item5 ? "Size→SLPM local estimate" : "CAPACITY NOT VERIFIED",
                    Status = status,
                    Score = t.Item1,
                    Why = t.Item6,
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
    }
}
