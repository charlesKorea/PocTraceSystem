using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 3: 설비 그룹 Matching 대상 POC의 Size→SLPM 수요 집계.
    /// 실설계 유량이 아니며 ESTIMATED/CONFIRMED는 SLPM 테이블 존재 여부에 따름.
    /// </summary>
    public sealed class UtilityDemandAnalysisService
    {
        private readonly IGraphCache _cache;
        private readonly FloorClassificationService _floors;
        private readonly SlpmFlowConfig _slpm;

        public UtilityDemandAnalysisService(
            IGraphCache cache,
            FloorClassificationService floors = null,
            SlpmFlowConfig slpm = null)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
            _floors = floors ?? new FloorClassificationService();
            _slpm = slpm ?? SlpmFlowConfig.Current();
        }

        public WorkbenchDemandResult Analyze(
            IReadOnlyList<NodeInfo> group,
            UtilityWorkbenchRequest request)
        {
            if (group == null)
                throw new ArgumentNullException(nameof(group));
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var result = new WorkbenchDemandResult();
            foreach (var eq in group)
            {
                // 층·설비수 집계는 설비 InstanceId + 설비 좌표(Z). POC 좌표로 층을 나누지 않음.
                bool eqUncertain;
                string eqFloor = _floors.Classify(eq.PosZ + request.OffsetZ, out eqUncertain);
                if (eqUncertain) result.EquipFloorUncertain = true;

                var item = new WorkbenchEquipmentItem
                {
                    EquipmentId = eq.InstanceId,
                    Tag = eq.Tag,
                    Name = eq.Name,
                    ConstructionCode = eq.ConstructionCode,
                    Sub1Name = eq.Sub1Name,
                    Sub2Name = eq.Sub2Name,
                    FloorId = eqFloor,
                    FloorUncertain = eqUncertain,
                    PosX = eq.PosX,
                    PosY = eq.PosY,
                    PosZ = eq.PosZ
                };

                var pocs = _cache.GetPocsByOwner(eq.InstanceId)
                    .Where(p => p != null && SpareNozzleRules.IsMatchingTargetEquipPoc(p))
                    .ToList();
                item.PocCount = pocs.Count;
                // Matching 대상 POC 0건 설비는 수량·목록·수요·맵에서 제외
                if (pocs.Count == 0)
                    continue;
                foreach (var poc in pocs)
                {
                    string ut = (poc.UtilityName ?? "").Trim();
                    if (ut.Length == 0) continue;
                    double raw = _slpm.GetSlpm(ut, poc.Size);
                    bool miss = raw < 0;
                    double d = miss ? 0 : raw;
                    if (miss)
                        result.Warnings.Add("SLPM_TABLE_MISS:" + ut);
                    item.DemandSlpm += d;
                    string key = WorkbenchAnalysisSupport.FloorUtKey(eqFloor, ut);
                    WorkbenchDemandBucket bucket;
                    if (!result.DemandByFloorUt.TryGetValue(key, out bucket))
                    {
                        bucket = new WorkbenchDemandBucket { FloorId = eqFloor, Utility = ut };
                        result.DemandByFloorUt[key] = bucket;
                    }
                    bucket.DemandSlpm += d;
                    bucket.EquipmentIds.Add(eq.InstanceId);
                    if (eqUncertain) bucket.UncertainFloor = true;
                    result.DemandLines.Add(new WorkbenchDemandLine
                    {
                        EquipmentId = eq.InstanceId,
                        Tag = eq.Tag,
                        ObjectName = eq.Name,
                        ConstructionCode = eq.ConstructionCode,
                        FloorId = eqFloor,
                        EquipPocId = poc.InstanceId,
                        EquipPocName = poc.PocName,
                        Utility = ut,
                        EquipSize = poc.Size,
                        DemandSlpm = WorkbenchAnalysisSupport.Round(d),
                        SlpmSource = SlpmFlowConfig.FileName,
                        SlpmTableMiss = miss
                    });
                }
                result.Equipment.Add(item);
                result.MapPoints.Add(new WorkbenchMapPoint
                {
                    Kind = "equipment",
                    Id = eq.InstanceId.ToString("D"),
                    Label = string.IsNullOrWhiteSpace(eq.Tag) ? eq.Name : eq.Tag,
                    FloorId = eqFloor,
                    Utility = "",
                    X = eq.PosX,
                    Y = eq.PosY,
                    Z = eq.PosZ,
                    Slpm = item.DemandSlpm,
                    Status = item.DemandSlpm > 0 ? "DEMAND" : "EMPTY"
                });
            }
            return result;
        }
    }
}
