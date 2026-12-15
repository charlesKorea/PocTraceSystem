using System;
using System.Collections.Generic;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 4: 층·UT별 local spare / connected 노즐 SLPM.
    /// Upstream 계통 공급은 계산하지 않으며 UNAVAILABLE이다.
    /// </summary>
    public sealed class UtilitySupplyAnalysisService
    {
        private readonly IGraphCache _cache;
        private readonly FloorClassificationService _floors;
        private readonly SlpmFlowConfig _slpm;
        private readonly int _mapSpareCap;
        private readonly int _mapConnCap;

        public UtilitySupplyAnalysisService(
            IGraphCache cache,
            FloorClassificationService floors = null,
            SlpmFlowConfig slpm = null,
            int mapSpareCap = 4000,
            int mapConnCap = 2000)
        {
            if (cache == null)
                throw new ArgumentNullException(nameof(cache));
            _cache = cache;
            _floors = floors ?? new FloorClassificationService();
            _slpm = slpm ?? SlpmFlowConfig.Current();
            _mapSpareCap = mapSpareCap;
            _mapConnCap = mapConnCap;
        }

        public WorkbenchSupplyInventory Build()
        {
            var inv = new WorkbenchSupplyInventory();
            int spareMapped = 0;
            int connMapped = 0;
            foreach (var poc in _cache.EnumeratePocs())
            {
                if (poc == null || !SpareNozzleRules.HasValidCoords(poc))
                    continue;
                NodeType type = _cache.GetNodeType(poc.OwnerId);
                if (type != NodeType.Nozzle)
                    continue;
                if (SpareNozzleRules.IsExcludedUtGroup(poc.UtilityGroupName))
                    continue;
                string ut = (poc.UtilityName ?? "").Trim();
                if (ut.Length == 0) continue;
                bool uncertain;
                string floor = _floors.Classify(poc.PosZ, out uncertain);
                string key = WorkbenchAnalysisSupport.FloorUtKey(floor, ut);
                double capacity = _slpm.GetSlpm(ut, poc.Size);
                if (capacity < 0) capacity = 0;

                if (SpareNozzleRules.IsOutletEmpty(poc))
                {
                    if (!SpareNozzleRules.IsEmptyNozzlePoc(poc, type))
                        continue;
                    NodeInfo owner;
                    if (!_cache.TryGetNode(poc.OwnerId, out owner) || owner == null)
                        continue;
                    List<WorkbenchSparePoint> list;
                    if (!inv.SpareByFloorUt.TryGetValue(key, out list))
                    {
                        list = new List<WorkbenchSparePoint>();
                        inv.SpareByFloorUt[key] = list;
                    }
                    list.Add(new WorkbenchSparePoint
                    {
                        Poc = poc,
                        Owner = owner,
                        FloorId = floor,
                        FloorUncertain = uncertain,
                        CapacitySlpm = capacity
                    });
                    if (spareMapped < _mapSpareCap)
                    {
                        spareMapped++;
                        inv.MapPoints.Add(new WorkbenchMapPoint
                        {
                            Kind = "spare",
                            Id = poc.InstanceId.ToString("D"),
                            Label = owner.Tag ?? owner.Name,
                            FloorId = floor,
                            Utility = ut,
                            X = poc.PosX,
                            Y = poc.PosY,
                            Z = poc.PosZ,
                            Slpm = capacity,
                            Status = capacity > 0 ? "SPARE" : "CAPACITY_UNKNOWN"
                        });
                    }
                }
                else
                {
                    double cur;
                    inv.ConnectedSlpmByFloorUt.TryGetValue(key, out cur);
                    inv.ConnectedSlpmByFloorUt[key] = cur + capacity;
                    if (connMapped < _mapConnCap)
                    {
                        connMapped++;
                        inv.MapPoints.Add(new WorkbenchMapPoint
                        {
                            Kind = "connected",
                            Id = poc.InstanceId.ToString("D"),
                            Label = ut,
                            FloorId = floor,
                            Utility = ut,
                            X = poc.PosX,
                            Y = poc.PosY,
                            Z = poc.PosZ,
                            Slpm = capacity,
                            Status = "CONNECTED"
                        });
                    }
                }
            }
            return inv;
        }
    }
}
