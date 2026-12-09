using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Web
{
    /// <summary>
    /// Digital Twin MVP: GraphCache → Scene/Object/Trace DTO.
    /// Pipe는 POC↔POC 직선 근사, 장비는 박스용 삽입점만. 엔진 재작성 없음.
    /// </summary>
    internal static class TwinSceneBuilder
    {
        public const int DefaultMaxHops = 4;
        public const int DefaultMaxPipes = 400;
        public const int HardMaxPipes = 2000;
        public const double EquipBoxMm = 800;

        public static object BuildScene(
            IGraphCache cache,
            NodeInfo equipment,
            int maxHops,
            int maxPipes)
        {
            if (cache == null)
                throw new ArgumentNullException("cache");
            if (equipment == null)
                throw new ArgumentNullException("equipment");

            if (maxHops < 1) maxHops = DefaultMaxHops;
            if (maxHops > 12) maxHops = 12;
            if (maxPipes < 1) maxPipes = DefaultMaxPipes;
            if (maxPipes > HardMaxPipes) maxPipes = HardMaxPipes;

            var warnings = new List<string>();
            var ownerIds = CollectOwnerIds(cache, equipment);
            var seedPocs = new List<PocData>();
            foreach (Guid ownerId in ownerIds)
            {
                foreach (var poc in cache.GetPocsByOwner(ownerId))
                {
                    if (poc != null)
                        seedPocs.Add(poc);
                }
            }

            if (seedPocs.Count == 0)
                warnings.Add("equipment-has-no-poc");

            var pocMap = new Dictionary<Guid, PocData>();
            var pipeMap = new Dictionary<Guid, PipeData>();
            var hopOfPipe = new Dictionary<Guid, int>();
            var queue = new Queue<Tuple<Guid, int>>();

            foreach (var poc in seedPocs)
            {
                if (poc == null || poc.InstanceId == Guid.Empty)
                    continue;
                pocMap[poc.InstanceId] = poc;
                queue.Enqueue(Tuple.Create(poc.InstanceId, 0));
            }

            while (queue.Count > 0 && pipeMap.Count < maxPipes)
            {
                var item = queue.Dequeue();
                Guid pocId = item.Item1;
                int hop = item.Item2;
                if (hop >= maxHops)
                    continue;

                PocData poc;
                if (!pocMap.TryGetValue(pocId, out poc) || poc == null)
                {
                    if (!cache.TryGetPoc(pocId, out poc) || poc == null)
                        continue;
                    pocMap[pocId] = poc;
                }

                Guid? outlet = poc.Outlet;
                if (!outlet.HasValue || outlet.Value == Guid.Empty)
                    continue;

                Guid pipeId;
                if (!cache.TryFindPipeIdByOutlet(poc.InstanceId, out pipeId)
                    && !cache.TryFindPipeIdByOutlet(outlet.Value, out pipeId))
                    continue;

                if (pipeMap.ContainsKey(pipeId))
                    continue;

                PipeData pipe;
                if (!cache.TryGetPipe(pipeId, out pipe) || pipe == null)
                    continue;

                pipeMap[pipeId] = pipe;
                hopOfPipe[pipeId] = hop + 1;

                foreach (var ep in pipe.Endpoints)
                {
                    if (ep == null || !ep.NormalizedTarget.HasValue)
                        continue;
                    Guid next = ep.NormalizedTarget.Value;
                    if (next == Guid.Empty)
                        continue;
                    PocData nextPoc;
                    if (!pocMap.ContainsKey(next))
                    {
                        if (cache.TryGetPoc(next, out nextPoc) && nextPoc != null)
                            pocMap[next] = nextPoc;
                        else
                            continue;
                    }
                    if (hop + 1 < maxHops)
                        queue.Enqueue(Tuple.Create(next, hop + 1));
                }
            }

            if (pipeMap.Count >= maxPipes)
                warnings.Add("pipe-limit-reached");

            var objects = new List<object>();
            var geometry = new List<object>();

            objects.Add(new
            {
                objectId = "equipment:" + equipment.InstanceId.ToString("D"),
                sourceType = "NodeInfo",
                sourceId = equipment.InstanceId.ToString("D"),
                objectType = "EQUIPMENT",
                tag = equipment.Tag,
                name = equipment.Name,
                constructionCode = equipment.ConstructionCode,
                sub1 = equipment.Sub1Name,
                posX = equipment.PosX,
                posY = equipment.PosY,
                posZ = equipment.PosZ
            });
            geometry.Add(new
            {
                objectId = "equipment:" + equipment.InstanceId.ToString("D"),
                primitive = "box",
                isApproximate = true,
                geometryQuality = "PlaceholderBox",
                cx = equipment.PosX,
                cy = equipment.PosY,
                cz = equipment.PosZ,
                sx = EquipBoxMm,
                sy = EquipBoxMm,
                sz = EquipBoxMm
            });

            foreach (var kv in pocMap)
            {
                var poc = kv.Value;
                bool zero = IsNearZero(poc.PosX, poc.PosY, poc.PosZ);
                if (zero)
                    warnings.Add("poc-zero-coord:" + poc.InstanceId.ToString("D"));
                objects.Add(new
                {
                    objectId = "poc:" + poc.InstanceId.ToString("D"),
                    sourceType = "PocData",
                    sourceId = poc.InstanceId.ToString("D"),
                    objectType = "POC",
                    tag = poc.Tag,
                    name = poc.PocName,
                    ownerId = poc.OwnerId.ToString("D"),
                    outlet = poc.Outlet.HasValue ? poc.Outlet.Value.ToString("D") : null,
                    utility = poc.UtilityName,
                    utilityGroup = poc.UtilityGroupName,
                    size = poc.Size,
                    posX = poc.PosX,
                    posY = poc.PosY,
                    posZ = poc.PosZ,
                    missingCoord = zero
                });
                if (!zero)
                {
                    double r = poc.Size > 0 ? Math.Max(20, poc.Size * 0.5) : 40;
                    geometry.Add(new
                    {
                        objectId = "poc:" + poc.InstanceId.ToString("D"),
                        primitive = "sphere",
                        isApproximate = true,
                        geometryQuality = "PocPoint",
                        cx = poc.PosX,
                        cy = poc.PosY,
                        cz = poc.PosZ,
                        radius = r
                    });
                }
            }

            foreach (var kv in pipeMap)
            {
                var pipe = kv.Value;
                Guid aId, bId;
                if (!TryPipeEnds(pipe, out aId, out bId))
                {
                    warnings.Add("pipe-missing-ends:" + pipe.PipeId.ToString("D"));
                    continue;
                }

                PocData aPoc, bPoc;
                bool hasA = pocMap.TryGetValue(aId, out aPoc) || (cache.TryGetPoc(aId, out aPoc) && aPoc != null);
                bool hasB = pocMap.TryGetValue(bId, out bPoc) || (cache.TryGetPoc(bId, out bPoc) && bPoc != null);
                if (!hasA || !hasB || aPoc == null || bPoc == null)
                {
                    warnings.Add("pipe-end-poc-missing:" + pipe.PipeId.ToString("D"));
                    continue;
                }

                bool aZero = IsNearZero(aPoc.PosX, aPoc.PosY, aPoc.PosZ);
                bool bZero = IsNearZero(bPoc.PosX, bPoc.PosY, bPoc.PosZ);
                if (aZero || bZero)
                {
                    warnings.Add("pipe-end-zero-coord:" + pipe.PipeId.ToString("D"));
                    continue;
                }

                double diameter = pipe.PipeSizeMm > 0 ? pipe.PipeSizeMm : 50;
                int hop;
                hopOfPipe.TryGetValue(pipe.PipeId, out hop);

                string pipeName = string.IsNullOrWhiteSpace(pipe.UtilityName) ? "기본 배관" : pipe.UtilityName;
                objects.Add(new
                {
                    objectId = "pipe:" + pipe.PipeId.ToString("D"),
                    sourceType = "PipeData",
                    sourceId = pipe.PipeId.ToString("D"),
                    objectType = "PIPE",
                    tag = null as string,
                    name = pipeName,
                    utility = pipe.UtilityName,
                    length = pipe.Length,
                    diameterInnerMm = diameter,
                    hop = hop,
                    outlet1 = aId.ToString("D"),
                    outlet2 = bId.ToString("D")
                });
                geometry.Add(new
                {
                    objectId = "pipe:" + pipe.PipeId.ToString("D"),
                    primitive = "cylinder",
                    isApproximate = true,
                    geometryQuality = "PocToPocStraight",
                    x1 = aPoc.PosX,
                    y1 = aPoc.PosY,
                    z1 = aPoc.PosZ,
                    x2 = bPoc.PosX,
                    y2 = bPoc.PosY,
                    z2 = bPoc.PosZ,
                    diameterMm = diameter
                });
            }

            var quality = BuildQuality(cache, seedPocs, pipeMap);

            return new
            {
                sceneId = "eq-" + equipment.InstanceId.ToString("D"),
                equipmentId = equipment.InstanceId.ToString("D"),
                db = cache.DbName,
                modelVersion = "graphcache",
                generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                coordinateSystem = new
                {
                    unit = "mm",
                    upAxis = "unverified",
                    handedness = "unverified",
                    origin = "world-or-fab-unverified",
                    diameterMeaning = "inner"
                },
                limits = new { maxHops, maxPipes, pipeCount = pipeMap.Count, pocCount = pocMap.Count },
                equipment = new
                {
                    tag = equipment.Tag,
                    name = equipment.Name,
                    constructionCode = equipment.ConstructionCode,
                    sub1 = equipment.Sub1Name,
                    posX = equipment.PosX,
                    posY = equipment.PosY,
                    posZ = equipment.PosZ
                },
                objects,
                geometry,
                quality,
                warnings = warnings.Distinct().Take(200).ToList()
            };
        }

        public static object BuildObjectDetail(IGraphCache cache, string objectType, Guid id)
        {
            string kind = (objectType ?? "").Trim().ToUpperInvariant();
            if (kind == "EQUIPMENT" || kind == "NODE")
            {
                NodeInfo node;
                if (!cache.TryGetNode(id, out node) || node == null)
                    return null;
                int pocCount = cache.GetPocsByOwner(id).Count();
                return new
                {
                    objectId = "equipment:" + id.ToString("D"),
                    objectType = "EQUIPMENT",
                    sourceId = id.ToString("D"),
                    tag = node.Tag,
                    name = node.Name,
                    constructionCode = node.ConstructionCode,
                    sub1 = node.Sub1Name,
                    sub2 = node.Sub2Name,
                    division = node.DivisionName,
                    posX = node.PosX,
                    posY = node.PosY,
                    posZ = node.PosZ,
                    pocCount,
                    geometryQuality = "PlaceholderBox"
                };
            }

            if (kind == "POC")
            {
                PocData poc;
                if (!cache.TryGetPoc(id, out poc) || poc == null)
                    return null;
                NodeInfo owner = null;
                cache.TryGetNode(poc.OwnerId, out owner);
                return new
                {
                    objectId = "poc:" + id.ToString("D"),
                    objectType = "POC",
                    sourceId = id.ToString("D"),
                    tag = poc.Tag,
                    name = poc.PocName,
                    ownerId = poc.OwnerId.ToString("D"),
                    ownerTag = owner == null ? null : owner.Tag,
                    outlet = poc.Outlet.HasValue ? poc.Outlet.Value.ToString("D") : null,
                    utility = poc.UtilityName,
                    utilityGroup = poc.UtilityGroupName,
                    size = poc.Size,
                    posX = poc.PosX,
                    posY = poc.PosY,
                    posZ = poc.PosZ,
                    bimDesignInfo = poc.BimDesignInfo,
                    geometryQuality = "PocPoint"
                };
            }

            if (kind == "PIPE")
            {
                PipeData pipe;
                if (!cache.TryGetPipe(id, out pipe) || pipe == null)
                    return null;
                Guid aId, bId;
                TryPipeEnds(pipe, out aId, out bId);
                string pipeName = string.IsNullOrWhiteSpace(pipe.UtilityName) ? "기본 배관" : pipe.UtilityName;
                return new
                {
                    objectId = "pipe:" + id.ToString("D"),
                    objectType = "PIPE",
                    sourceId = id.ToString("D"),
                    name = pipeName,
                    utility = pipe.UtilityName,
                    length = pipe.Length,
                    diameterInnerMm = pipe.PipeSizeMm,
                    outlet1 = aId == Guid.Empty ? null : aId.ToString("D"),
                    outlet2 = bId == Guid.Empty ? null : bId.ToString("D"),
                    userName = pipe.UserName,
                    opTime = pipe.OpTime.HasValue ? pipe.OpTime.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    geometryQuality = "PocToPocStraight",
                    isApproximate = true
                };
            }

            return null;
        }

        public static object BuildTraceDto(IList<TraceResult> results, string startKey)
        {
            string traceId = Guid.NewGuid().ToString("N");
            var nodes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var edges = new List<object>();
            var branches = new List<object>();
            var warnings = new List<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (results == null)
                results = new List<TraceResult>();

            for (int b = 0; b < results.Count; b++)
            {
                var tr = results[b];
                if (tr == null)
                    continue;

                var pipeIds = new List<string>();
                var stepViews = new List<object>();
                Guid? prevPipe = null;
                Guid? prevNode = null;

                if (tr.StartPocId != Guid.Empty)
                {
                    string sid = tr.StartPocId.ToString("D");
                    visited.Add("poc:" + sid);
                    if (!nodes.ContainsKey("poc:" + sid))
                    {
                        nodes["poc:" + sid] = new
                        {
                            objectId = "poc:" + sid,
                            objectType = "POC",
                            sourceId = sid,
                            tag = tr.StartEquipmentTag,
                            name = "Start POC"
                        };
                    }
                }

                if (tr.Steps != null)
                {
                    for (int i = 0; i < tr.Steps.Count; i++)
                    {
                        var step = tr.Steps[i];
                        if (step == null)
                            continue;
                        string type = (step.NodeType ?? "").Trim();
                        bool isPipe = string.Equals(type, "Pipe", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(type, "PIPE", StringComparison.OrdinalIgnoreCase);
                        string objectType = isPipe ? "PIPE" : (string.IsNullOrEmpty(type) ? "NODE" : type.ToUpperInvariant());
                        string oid = (isPipe ? "pipe:" : "node:") + step.NodeId.ToString("D");
                        if (string.Equals(objectType, "POC", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(type, "Nozzle", StringComparison.OrdinalIgnoreCase))
                            oid = "poc:" + step.NodeId.ToString("D");

                        visited.Add(oid);
                        if (!nodes.ContainsKey(oid))
                        {
                            string display = step.NodeName;
                            if (isPipe && string.IsNullOrWhiteSpace(display))
                                display = "기본 배관";
                            nodes[oid] = new
                            {
                                objectId = oid,
                                objectType = objectType,
                                sourceId = step.NodeId.ToString("D"),
                                tag = null as string,
                                name = display,
                                length = step.Length
                            };
                        }

                        stepViews.Add(new
                        {
                            stepIndex = step.StepIndex,
                            objectId = oid,
                            objectType = objectType,
                            name = step.NodeName,
                            length = step.Length,
                            outletUsed = step.OutletUsed.HasValue ? step.OutletUsed.Value.ToString("D") : null
                        });

                        if (isPipe)
                        {
                            pipeIds.Add(step.NodeId.ToString("D"));
                            if (prevNode.HasValue)
                            {
                                edges.Add(new
                                {
                                    from = "poc:" + prevNode.Value.ToString("D"),
                                    to = "pipe:" + step.NodeId.ToString("D"),
                                    pipeId = step.NodeId.ToString("D"),
                                    branchIndex = b
                                });
                            }
                            prevPipe = step.NodeId;
                        }
                        else
                        {
                            if (prevPipe.HasValue)
                            {
                                edges.Add(new
                                {
                                    from = "pipe:" + prevPipe.Value.ToString("D"),
                                    to = oid,
                                    pipeId = prevPipe.Value.ToString("D"),
                                    branchIndex = b
                                });
                            }
                            prevNode = step.NodeId;
                            prevPipe = null;
                        }
                    }
                }

                if (tr.STATUS == "EMP" || tr.STATUS == "ING" || tr.STATUS == "ERR")
                    warnings.Add("branch-" + b.ToString(CultureInfo.InvariantCulture) + "-" + tr.STATUS);

                branches.Add(new
                {
                    branchIndex = b,
                    startPocId = tr.StartPocId.ToString("D"),
                    endStatus = tr.STATUS,
                    endName = tr.EndName,
                    endPocId = tr.EndPocId.HasValue ? tr.EndPocId.Value.ToString("D") : null,
                    totalLength = tr.TotalLength,
                    hopCount = tr.HopCountDisplay,
                    pipeIds,
                    steps = stepViews
                });
            }

            return new
            {
                traceId,
                startKey = startKey,
                startObjectId = results.Count > 0 && results[0] != null
                    ? results[0].StartNodeGUID.ToString("D")
                    : null,
                nodeCount = nodes.Count,
                edgeCount = edges.Count,
                branchCount = branches.Count,
                nodes = nodes.Values.ToList(),
                edges,
                branches,
                visitedObjectIds = visited.ToList(),
                warnings,
                truncated = false
            };
        }

        public static object BuildSpaces(IGraphCache cache)
        {
            var list = cache.Spaces ?? (IReadOnlyList<SpaceZone>)new List<SpaceZone>();
            return new
            {
                db = cache.DbName,
                count = list.Count,
                spaces = list.Take(2000).Select(s => new
                {
                    name = s.SpaceName,
                    posX = s.PositionX,
                    posY = s.PositionY,
                    posZ = s.PositionZ,
                    sizeX = s.SizeX,
                    sizeY = s.SizeY,
                    sizeZ = s.SizeZ
                }).ToList()
            };
        }

        public static NodeInfo ResolveEquipment(IGraphCache cache, bool byCode, string key, bool partial)
        {
            IReadOnlyList<NodeInfo> nodes = byCode
                ? cache.FindNodesByConstructionCode(key, partial)
                : cache.FindNodesByTag(key, partial);
            if (nodes == null || nodes.Count == 0)
                return null;

            NodeInfo best = null;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n == null)
                    continue;
                if (n.Type != NodeType.Equipment && n.Type != NodeType.Unknown)
                    continue;
                if (IsMainSub1(n.Sub1Name))
                    return n;
                if (best == null)
                    best = n;
            }
            return best ?? nodes[0];
        }

        private static bool IsMainSub1(string sub1)
        {
            if (string.IsNullOrWhiteSpace(sub1))
                return false;
            string s = sub1.Trim();
            return s.IndexOf("MAIN", StringComparison.OrdinalIgnoreCase) >= 0
                || s.StartsWith("1-", StringComparison.OrdinalIgnoreCase);
        }

        private static HashSet<Guid> CollectOwnerIds(IGraphCache cache, NodeInfo equipment)
        {
            var set = new HashSet<Guid>();
            Guid root = cache.ResolveCompositeRoot(equipment.InstanceId);
            if (root == Guid.Empty)
                root = equipment.InstanceId;
            set.Add(root);
            set.Add(equipment.InstanceId);

            foreach (var node in cache.EnumerateNodes())
            {
                if (node == null)
                    continue;
                if (node.ParentInstanceId != Guid.Empty
                    && (node.ParentInstanceId == root || node.ParentInstanceId == equipment.InstanceId))
                    set.Add(node.InstanceId);
            }
            return set;
        }

        private static bool TryPipeEnds(PipeData pipe, out Guid a, out Guid b)
        {
            a = Guid.Empty;
            b = Guid.Empty;
            if (pipe == null || pipe.Endpoints == null)
                return false;
            var ids = new List<Guid>();
            foreach (var ep in pipe.Endpoints)
            {
                if (ep == null || !ep.NormalizedTarget.HasValue)
                    continue;
                Guid t = ep.NormalizedTarget.Value;
                if (t != Guid.Empty)
                    ids.Add(t);
            }
            if (ids.Count < 2)
                return false;
            a = ids[0];
            b = ids[1];
            return true;
        }

        private static bool IsNearZero(double x, double y, double z)
        {
            return Math.Abs(x) < 0.05 && Math.Abs(y) < 0.05 && Math.Abs(z) < 0.05;
        }

        private static object BuildQuality(IGraphCache cache, List<PocData> seedPocs, Dictionary<Guid, PipeData> pipes)
        {
            int openPoc = 0;
            int zeroPoc = 0;
            var openSamples = new List<object>();
            foreach (var poc in seedPocs)
            {
                if (poc == null)
                    continue;
                if (IsNearZero(poc.PosX, poc.PosY, poc.PosZ))
                    zeroPoc++;
                if (!poc.Outlet.HasValue || poc.Outlet.Value == Guid.Empty)
                {
                    openPoc++;
                    if (openSamples.Count < 50)
                    {
                        openSamples.Add(new
                        {
                            pocId = poc.InstanceId.ToString("D"),
                            name = poc.PocName,
                            utility = poc.UtilityName
                        });
                    }
                }
            }

            int thinPipe = 0;
            foreach (var pipe in pipes.Values)
            {
                if (pipe != null && pipe.PipeSizeMm <= 0)
                    thinPipe++;
            }

            return new
            {
                openPocCount = openPoc,
                zeroCoordPocCount = zeroPoc,
                pipeWithoutDiameterCount = thinPipe,
                openPocs = openSamples
            };
        }
    }
}
