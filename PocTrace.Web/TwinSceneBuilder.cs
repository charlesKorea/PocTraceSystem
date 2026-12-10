using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Web
{
    /// <summary>
    /// Digital Twin Scene/Trace/Health DTO. TraceEngine·GraphCache 포맷을 변경하지 않는다.
    /// Pipe=POC↔POC 직선 근사, Equipment=placeholder 박스.
    /// </summary>
    internal static class TwinSceneBuilder
    {
        public const int DefaultMaxHops = 4;
        public const int DefaultMaxPipes = 400;
        public const int HardMaxPipes = 2000;
        public const double EquipBoxMm = 800;
        public const double NearZeroEps = 0.05;

        public static string ObjectId(string kind, Guid id)
        {
            return kind + ":" + id.ToString("D");
        }

        public static bool TryParseObjectId(string objectId, out string kind, out Guid id)
        {
            kind = null;
            id = Guid.Empty;
            if (string.IsNullOrWhiteSpace(objectId))
                return false;
            int colon = objectId.IndexOf(':');
            if (colon <= 0 || colon >= objectId.Length - 1)
                return false;
            kind = objectId.Substring(0, colon).Trim().ToLowerInvariant();
            return Guid.TryParse(objectId.Substring(colon + 1).Trim(), out id) && id != Guid.Empty;
        }

        /// <summary>Trace step objectId → Scene에서 강조 가능한 ID 목록.</summary>
        public static List<string> NormalizeToSceneIds(string objectId, IGraphCache cache)
        {
            var list = new List<string>();
            string kind;
            Guid id;
            if (!TryParseObjectId(objectId, out kind, out id))
                return list;

            if (kind == "pipe" || kind == "poc" || kind == "equipment")
            {
                list.Add(ObjectId(kind, id));
                return list;
            }

            if (kind == "node")
            {
                NodeInfo node;
                if (cache != null && cache.TryGetNode(id, out node) && node != null)
                {
                    if (node.Type == NodeType.Equipment || node.Type == NodeType.Unknown)
                        list.Add(ObjectId("equipment", id));
                    else if (node.Type == NodeType.Nozzle)
                        list.Add(ObjectId("poc", id));
                }
                list.Add(ObjectId("node", id));
                list.Add(ObjectId("equipment", id));
                list.Add(ObjectId("poc", id));
                return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            list.Add(objectId);
            return list;
        }

        public static object SearchEquipment(IGraphCache cache, bool byCode, string key, int limit)
        {
            if (limit < 1) limit = 20;
            if (limit > 100) limit = 100;
            key = (key ?? "").Trim();
            var nodes = byCode
                ? cache.FindNodesByConstructionCode(key, true)
                : cache.FindNodesByTag(key, true);
            var rows = new List<object>();
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count && rows.Count < limit; i++)
                {
                    var n = nodes[i];
                    if (n == null) continue;
                    if (n.Type != NodeType.Equipment && n.Type != NodeType.Unknown)
                        continue;
                    rows.Add(new
                    {
                        objectId = ObjectId("equipment", n.InstanceId),
                        sourceId = n.InstanceId.ToString("D"),
                        tag = n.Tag,
                        name = n.Name,
                        constructionCode = n.ConstructionCode,
                        sub1 = n.Sub1Name,
                        sub2 = n.Sub2Name,
                        isMainSub1 = IsMainSub1(n.Sub1Name),
                        posX = n.PosX,
                        posY = n.PosY,
                        posZ = n.PosZ,
                        missingCoord = IsNearZero(n.PosX, n.PosY, n.PosZ)
                    });
                }
            }
            return new
            {
                db = cache.DbName,
                key,
                byConstructionCode = byCode,
                count = rows.Count,
                equipment = rows
            };
        }

        public static object BuildScene(
            IGraphCache cache,
            NodeInfo equipment,
            int maxHops,
            int maxPipes)
        {
            if (cache == null) throw new ArgumentNullException("cache");
            if (equipment == null) throw new ArgumentNullException("equipment");

            if (maxHops < 1) maxHops = DefaultMaxHops;
            if (maxHops > 12) maxHops = 12;
            if (maxPipes < 1) maxPipes = DefaultMaxPipes;
            if (maxPipes > HardMaxPipes) maxPipes = HardMaxPipes;

            var warnings = new List<string>();
            var issues = new List<TwinHealthIssue>();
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
            {
                warnings.Add("equipment-has-no-poc");
                issues.Add(Issue("equipment-has-no-poc", "error",
                    ObjectId("equipment", equipment.InstanceId),
                    "설비에 POC 없음", "设备无 POC",
                    "선택한 설비(및 콤비 부속)에 POC가 없습니다.", "所选设备(含组合附属)没有 POC。"));
            }

            var pocMap = new Dictionary<Guid, PocData>();
            var pipeMap = new Dictionary<Guid, PipeData>();
            var hopOfPipe = new Dictionary<Guid, int>();
            var enqueuedHop = new Dictionary<Guid, int>();
            var queue = new Queue<Tuple<Guid, int>>();

            foreach (var poc in seedPocs)
            {
                if (poc == null || poc.InstanceId == Guid.Empty)
                    continue;
                pocMap[poc.InstanceId] = poc;
                enqueuedHop[poc.InstanceId] = 0;
                queue.Enqueue(Tuple.Create(poc.InstanceId, 0));
            }

            bool pipeLimitHit = false;
            while (queue.Count > 0)
            {
                if (pipeMap.Count >= maxPipes)
                {
                    pipeLimitHit = true;
                    break;
                }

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

                // DDW: Outlet=connected_poc_id 해석. 비어 있어도 배관 endpoint가 이 POC를
                // 가리키면 TryFindPipeIdByOutlet(poc)로 잡을 수 있다(S5D outlet 열 없음).
                Guid pipeId = Guid.Empty;
                bool foundPipe = cache.TryFindPipeIdByOutlet(poc.InstanceId, out pipeId);
                if (!foundPipe)
                {
                    Guid? outlet = poc.Outlet;
                    if (outlet.HasValue && outlet.Value != Guid.Empty)
                        foundPipe = cache.TryFindPipeIdByOutlet(outlet.Value, out pipeId);
                }
                if (!foundPipe || pipeId == Guid.Empty)
                    continue;

                if (pipeMap.ContainsKey(pipeId))
                    continue;

                PipeData pipe;
                if (!cache.TryGetPipe(pipeId, out pipe) || pipe == null)
                    continue;

                pipeMap[pipeId] = pipe;
                hopOfPipe[pipeId] = hop + 1;

                int endpointCount = CountConnectedEnds(pipe);
                if (endpointCount >= 3)
                {
                    warnings.Add("pipe-multi-endpoint:" + pipe.PipeId.ToString("D"));
                    issues.Add(Issue("pipe-multi-endpoint", "warn",
                        ObjectId("pipe", pipe.PipeId),
                        "다중 endpoint Pipe", "多端点 Pipe",
                        "유효 endpoint가 " + endpointCount + "개입니다. Scene은 첫 두 점만 직선으로 표시합니다.",
                        "有效端点 " + endpointCount + " 个。Scene 仅用前两点画直线。"));
                }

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
                    int nextHop = hop + 1;
                    if (nextHop >= maxHops)
                        continue;
                    int prev;
                    if (enqueuedHop.TryGetValue(next, out prev) && prev <= nextHop)
                        continue;
                    enqueuedHop[next] = nextHop;
                    queue.Enqueue(Tuple.Create(next, nextHop));
                }
            }

            if (pipeLimitHit)
            {
                warnings.Add("pipe-limit-reached");
                issues.Add(Issue("pipe-limit-reached", "info",
                    ObjectId("equipment", equipment.InstanceId),
                    "Scene Pipe 상한", "Scene Pipe 上限",
                    "maxPipes=" + maxPipes + "에 도달해 일부만 표시됩니다.",
                    "已达 maxPipes=" + maxPipes + "，仅显示部分。"));
            }

            var objects = new List<object>();
            var geometry = new List<object>();
            var treePocs = new List<object>();
            var treePipes = new List<object>();

            // 설비 Node.Pos와 POC 삽입점은 원천이 달라 멀리 떨어질 수 있다.
            // Scene 박스 위치는 seed POC 군집 중심을 우선(배관 연결과 같은 공간).
            double boxX = equipment.PosX, boxY = equipment.PosY, boxZ = equipment.PosZ;
            string equipPlacement = "node-pos";
            int pocCoordN = 0;
            double sumX = 0, sumY = 0, sumZ = 0;
            foreach (var sp in seedPocs)
            {
                if (sp == null || IsNearZero(sp.PosX, sp.PosY, sp.PosZ))
                    continue;
                sumX += sp.PosX;
                sumY += sp.PosY;
                sumZ += sp.PosZ;
                pocCoordN++;
            }
            if (pocCoordN > 0)
            {
                boxX = sumX / pocCoordN;
                boxY = sumY / pocCoordN;
                boxZ = sumZ / pocCoordN;
                equipPlacement = "poc-centroid";
                double dx = boxX - equipment.PosX;
                double dy = boxY - equipment.PosY;
                double dz = boxZ - equipment.PosZ;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dist > EquipBoxMm * 2)
                {
                    warnings.Add("equipment-node-pos-offset");
                    issues.Add(Issue("equipment-node-pos-offset", "info",
                        ObjectId("equipment", equipment.InstanceId),
                        "설비 Node.Pos ≠ POC 군집", "设备 Node.Pos ≠ POC 群",
                        "Node.Pos와 POC 중심 거리 " + Math.Round(dist, 0) + "mm. 박스는 POC 중심에 두고 Node.Pos는 작은 표식으로만 표시합니다.",
                        "Node.Pos 与 POC 中心距离 " + Math.Round(dist, 0) + "mm。盒子放在 POC 中心，Node.Pos 仅作小标记。"));
                }
            }

            bool eqZero = IsNearZero(equipment.PosX, equipment.PosY, equipment.PosZ);
            if (eqZero && pocCoordN == 0)
            {
                warnings.Add("equipment-coordinate-suspect");
                issues.Add(Issue("coordinate-suspect", "warn",
                    ObjectId("equipment", equipment.InstanceId),
                    "설비 좌표 의심", "设备坐标存疑",
                    "Pos가 (0,0,0) 근처입니다. 원점 실배치일 수도 있어 누락으로 단정하지 않습니다.",
                    "坐标接近 (0,0,0)。可能是原点实位，不断定为缺失。"));
            }

            string eqOid = ObjectId("equipment", equipment.InstanceId);
            objects.Add(new
            {
                objectId = eqOid,
                sourceType = "NodeInfo",
                sourceId = equipment.InstanceId.ToString("D"),
                objectType = "EQUIPMENT",
                tag = equipment.Tag,
                name = equipment.Name,
                constructionCode = equipment.ConstructionCode,
                sub1 = equipment.Sub1Name,
                posX = equipment.PosX,
                posY = equipment.PosY,
                posZ = equipment.PosZ,
                displayX = boxX,
                displayY = boxY,
                displayZ = boxZ,
                placement = equipPlacement,
                geometryQuality = "PlaceholderBox",
                isApproximate = true,
                missingCoord = eqZero && pocCoordN == 0
            });
            geometry.Add(new
            {
                objectId = eqOid,
                primitive = "box",
                isApproximate = true,
                geometryQuality = "PlaceholderBox",
                cx = boxX,
                cy = boxY,
                cz = boxZ,
                sx = EquipBoxMm,
                sy = EquipBoxMm,
                sz = EquipBoxMm
            });

            // Node.Pos가 박스와 다르면 원천 좌표 표식
            if (equipPlacement == "poc-centroid" && !eqZero)
            {
                double ndx = boxX - equipment.PosX;
                double ndy = boxY - equipment.PosY;
                double ndz = boxZ - equipment.PosZ;
                if (Math.Sqrt(ndx * ndx + ndy * ndy + ndz * ndz) > 50)
                {
                    string nodeMarkId = eqOid + ":node-pos";
                    geometry.Add(new
                    {
                        objectId = nodeMarkId,
                        primitive = "sphere",
                        isApproximate = true,
                        geometryQuality = "NodePosMarker",
                        cx = equipment.PosX,
                        cy = equipment.PosY,
                        cz = equipment.PosZ,
                        radius = 60.0
                    });
                    geometry.Add(new
                    {
                        objectId = eqOid + ":node-link",
                        primitive = "line",
                        isApproximate = true,
                        geometryQuality = "OwnerStub",
                        x1 = equipment.PosX,
                        y1 = equipment.PosY,
                        z1 = equipment.PosZ,
                        x2 = boxX,
                        y2 = boxY,
                        z2 = boxZ
                    });
                }
            }

            // 설비(표시 위치) → 미연결 seed POC만 소유 스텁 (배관 연결 POC는 줄 생략)
            foreach (var sp in seedPocs)
            {
                if (sp == null || IsNearZero(sp.PosX, sp.PosY, sp.PosZ))
                    continue;
                if (IsPocLinked(cache, sp, pipeMap))
                    continue;
                geometry.Add(new
                {
                    objectId = ObjectId("poc", sp.InstanceId) + ":owner-stub",
                    primitive = "line",
                    isApproximate = true,
                    geometryQuality = "OwnerStub",
                    x1 = boxX,
                    y1 = boxY,
                    z1 = boxZ,
                    x2 = sp.PosX,
                    y2 = sp.PosY,
                    z2 = sp.PosZ
                });
            }

            foreach (var kv in pocMap)
            {
                var poc = kv.Value;
                bool zero = IsNearZero(poc.PosX, poc.PosY, poc.PosZ);
                string oid = ObjectId("poc", poc.InstanceId);
                if (zero)
                {
                    warnings.Add("poc-coordinate-suspect:" + poc.InstanceId.ToString("D"));
                    issues.Add(Issue("coordinate-suspect", "warn", oid,
                        "POC 좌표 의심", "POC 坐标存疑",
                        "Pos가 (0,0,0) 근처입니다.", "坐标接近 (0,0,0)。"));
                }
                // DDW는 S5D outlet 열이 없고 connected_poc_id→Outlet. 배관 endpoint 역인덱스도 본다.
                if (!IsPocLinked(cache, poc, pipeMap))
                {
                    string sev = IsLikelySparePocName(poc) ? "info" : "warn";
                    issues.Add(Issue("open-poc", sev, oid,
                        "Open POC", "Open POC",
                        "connected_poc_id/Outlet 비어 있고 Scene 배관 endpoint에도 없음(예비·미연결 가능).",
                        "connected_poc_id/Outlet 为空，且 Scene 管段端点也无(可能备用/未连接)。"));
                }

                objects.Add(new
                {
                    objectId = oid,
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
                    missingCoord = zero,
                    geometryQuality = "PocPoint",
                    isApproximate = true
                });
                treePocs.Add(new { objectId = oid, name = poc.PocName ?? poc.Tag, utility = poc.UtilityName });
                if (!zero)
                {
                    double r = poc.Size > 0 ? Math.Max(20, poc.Size * 0.5) : 40;
                    geometry.Add(new
                    {
                        objectId = oid,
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
                string oid = ObjectId("pipe", pipe.PipeId);
                int epCount = CountConnectedEnds(pipe);
                Guid aId, bId;
                if (!TryPipeEnds(pipe, out aId, out bId))
                {
                    warnings.Add("pipe-incomplete-ends:" + pipe.PipeId.ToString("D"));
                    issues.Add(Issue("pipe-incomplete-ends", "error", oid,
                        "Pipe endpoint 부족", "Pipe 端点不足",
                        "유효 endpoint가 2개 미만입니다.", "有效端点少于 2 个。"));
                    objects.Add(new
                    {
                        objectId = oid,
                        sourceType = "PipeData",
                        sourceId = pipe.PipeId.ToString("D"),
                        objectType = "PIPE",
                        name = string.IsNullOrWhiteSpace(pipe.UtilityName) ? "기본 배관" : pipe.UtilityName,
                        utility = pipe.UtilityName,
                        length = pipe.Length,
                        diameterInnerMm = pipe.PipeSizeMm,
                        endpointCount = epCount,
                        geometryQuality = "Unavailable",
                        isApproximate = true
                    });
                    continue;
                }

                PocData aPoc, bPoc;
                bool hasA = pocMap.TryGetValue(aId, out aPoc) || (cache.TryGetPoc(aId, out aPoc) && aPoc != null);
                bool hasB = pocMap.TryGetValue(bId, out bPoc) || (cache.TryGetPoc(bId, out bPoc) && bPoc != null);
                if (!hasA || !hasB || aPoc == null || bPoc == null)
                {
                    issues.Add(Issue("pipe-end-poc-missing", "error", oid,
                        "Pipe 끝 POC 없음", "Pipe 端点 POC 缺失",
                        "endpoint POC를 캐시에서 찾지 못했습니다.", "缓存中找不到端点 POC。"));
                    continue;
                }

                bool aZero = IsNearZero(aPoc.PosX, aPoc.PosY, aPoc.PosZ);
                bool bZero = IsNearZero(bPoc.PosX, bPoc.PosY, bPoc.PosZ);
                if (aZero || bZero)
                {
                    issues.Add(Issue("pipe-end-coordinate-suspect", "warn", oid,
                        "Pipe 끝 좌표 의심", "Pipe 端点坐标存疑",
                        "한쪽 끝 POC 좌표가 (0,0,0) 근처라 직선을 생략합니다.",
                        "一端坐标接近 (0,0,0)，省略直线。"));
                    continue;
                }

                if (pipe.PipeSizeMm <= 0)
                {
                    issues.Add(Issue("diameter-missing", "warn", oid,
                        "직경 누락", "缺直径",
                        "PipeSizeMm(내경)이 없거나 0입니다. 표시는 50mm 가정.",
                        "PipeSizeMm(内径)为空或0。显示假定 50mm。"));
                }

                double diameter = pipe.PipeSizeMm > 0 ? pipe.PipeSizeMm : 50;
                int hop;
                hopOfPipe.TryGetValue(pipe.PipeId, out hop);
                string pipeName = string.IsNullOrWhiteSpace(pipe.UtilityName) ? "기본 배관" : pipe.UtilityName;

                objects.Add(new
                {
                    objectId = oid,
                    sourceType = "PipeData",
                    sourceId = pipe.PipeId.ToString("D"),
                    objectType = "PIPE",
                    tag = null as string,
                    name = pipeName,
                    utility = pipe.UtilityName,
                    length = pipe.Length,
                    diameterInnerMm = pipe.PipeSizeMm,
                    endpointCount = epCount,
                    hop = hop,
                    outlet1 = aId.ToString("D"),
                    outlet2 = bId.ToString("D"),
                    userName = pipe.UserName,
                    companyName = pipe.CompanyName,
                    opTime = pipe.OpTime.HasValue ? pipe.OpTime.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    geometryQuality = "PocToPocStraight",
                    isApproximate = true
                });
                treePipes.Add(new { objectId = oid, name = pipeName, length = pipe.Length, hop });
                geometry.Add(new
                {
                    objectId = oid,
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

            int errN = 0, warnN = 0, infoN = 0, openN = 0, coordN = 0, diamN = 0;
            for (int i = 0; i < issues.Count; i++)
            {
                var it = issues[i];
                if (it.Severity == "error") errN++;
                else if (it.Severity == "warn") warnN++;
                else infoN++;
                if (it.Code == "open-poc") openN++;
                if (it.Code == "coordinate-suspect" || it.Code == "pipe-end-coordinate-suspect") coordN++;
                if (it.Code == "diameter-missing") diamN++;
            }

            var health = new
            {
                label = "Connection/Data Readiness",
                note = "설계 완료율·설치 품질 아님. 박스=설비·구=POC·직선=배관 근사·점선=미연결 소유 스텁. Journey는 Trace 후 Branch 필요.",
                issueCount = issues.Count,
                errorCount = errN,
                warnCount = warnN,
                infoCount = infoN,
                openPocCount = openN,
                coordinateSuspectCount = coordN,
                pipeWithoutDiameterCount = diamN,
                pipeLimitReached = pipeLimitHit
            };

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
                    origin = "unverified",
                    diameterMeaning = "inner",
                    trust = "unverified",
                    note = "축·원점은 현장 검증 전입니다. Calibration Preview만 가능하며 기본 적용하지 않습니다."
                },
                geometryLegend = new
                {
                    equipment = "PlaceholderBox 800mm — seed POC 군집 중심(없으면 Node.Pos). 실외형 아님",
                    equipmentNodePos = "작은 구체+점선 = GraphCache Node.Pos (POC와 원천이 다를 수 있음)",
                    pipe = "PocToPocStraight — 중심선/Elbow 아님",
                    poc = "PocPoint — 삽입점 구체",
                    ownerStub = "설비↔POC 소유 연결(점선) — 배관이 아님"
                },
                placement = new
                {
                    equipment = equipPlacement,
                    note = equipPlacement == "poc-centroid"
                        ? "설비 박스는 seed POC 중심에 배치했습니다. Tag/Node.Pos와 위치가 다를 수 있습니다."
                        : "seed POC 좌표가 없어 설비 박스를 Node.Pos에 둡니다."
                },
                limits = new
                {
                    maxHops,
                    maxPipes,
                    pipeCount = pipeMap.Count,
                    pocCount = pocMap.Count,
                    pipeLimitReached = pipeLimitHit,
                    partialScene = pipeLimitHit
                },
                equipment = new
                {
                    objectId = ObjectId("equipment", equipment.InstanceId),
                    tag = equipment.Tag,
                    name = equipment.Name,
                    constructionCode = equipment.ConstructionCode,
                    sub1 = equipment.Sub1Name,
                    posX = equipment.PosX,
                    posY = equipment.PosY,
                    posZ = equipment.PosZ
                },
                tree = new
                {
                    equipment = ObjectId("equipment", equipment.InstanceId),
                    pocs = treePocs,
                    pipes = treePipes
                },
                objects,
                geometry,
                health,
                healthIssues = issues.Take(500).ToList(),
                quality = health,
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
                    objectId = ObjectId("equipment", id),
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
                    geometryQuality = "PlaceholderBox",
                    isApproximate = true,
                    nextActions = new[] { "scene", "trace", "spare-match" }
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
                    objectId = ObjectId("poc", id),
                    objectType = "POC",
                    sourceId = id.ToString("D"),
                    tag = poc.Tag,
                    name = poc.PocName,
                    ownerId = poc.OwnerId.ToString("D"),
                    ownerTag = owner == null ? null : owner.Tag,
                    ownerObjectId = owner == null ? null : ObjectId("equipment", owner.InstanceId),
                    outlet = poc.Outlet.HasValue ? poc.Outlet.Value.ToString("D") : null,
                    utility = poc.UtilityName,
                    utilityGroup = poc.UtilityGroupName,
                    size = poc.Size,
                    posX = poc.PosX,
                    posY = poc.PosY,
                    posZ = poc.PosZ,
                    bimDesignInfo = poc.BimDesignInfo,
                    geometryQuality = "PocPoint",
                    isApproximate = true,
                    nextActions = new[] { "locate", "trace" }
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
                    objectId = ObjectId("pipe", id),
                    objectType = "PIPE",
                    sourceId = id.ToString("D"),
                    name = pipeName,
                    utility = pipe.UtilityName,
                    length = pipe.Length,
                    diameterInnerMm = pipe.PipeSizeMm,
                    endpointCount = CountConnectedEnds(pipe),
                    outlet1 = aId == Guid.Empty ? null : aId.ToString("D"),
                    outlet2 = bId == Guid.Empty ? null : bId.ToString("D"),
                    userName = pipe.UserName,
                    companyName = pipe.CompanyName,
                    opTime = pipe.OpTime.HasValue ? pipe.OpTime.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    geometryQuality = "PocToPocStraight",
                    isApproximate = true,
                    nextActions = new[] { "locate", "trace", "change-filter" }
                };
            }

            return null;
        }

        public static object BuildTraceDto(IList<TraceResult> results, string startKey, IGraphCache cache)
        {
            string traceId = Guid.NewGuid().ToString("N");
            var nodes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var edges = new List<object>();
            var branches = new List<object>();
            var warnings = new List<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sceneIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var overlayGeometry = new List<object>();
            var overlaySeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (results == null)
                results = new List<TraceResult>();

            for (int b = 0; b < results.Count; b++)
            {
                var tr = results[b];
                if (tr == null)
                    continue;

                var pipeIds = new List<string>();
                var stepViews = new List<object>();
                var branchSceneIds = new List<string>();
                Guid? prevPipe = null;
                Guid? prevNode = null;

                if (tr.StartNodeGUID != Guid.Empty)
                {
                    string eq = ObjectId("equipment", tr.StartNodeGUID);
                    sceneIds.Add(eq);
                    branchSceneIds.Add(eq);
                }

                if (tr.StartPocId != Guid.Empty)
                {
                    string sid = tr.StartPocId.ToString("D");
                    string pocOid = ObjectId("poc", tr.StartPocId);
                    visited.Add(pocOid);
                    sceneIds.Add(pocOid);
                    branchSceneIds.Add(pocOid);
                    if (!nodes.ContainsKey(pocOid))
                    {
                        nodes[pocOid] = new
                        {
                            objectId = pocOid,
                            objectType = "POC",
                            sourceId = sid,
                            tag = tr.StartEquipmentTag,
                            name = "Start POC",
                            sceneObjectIds = new[] { pocOid }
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
                        bool isPipe = string.Equals(type, "Pipe", StringComparison.OrdinalIgnoreCase);
                        string objectType;
                        string oid;
                        if (isPipe)
                        {
                            objectType = "PIPE";
                            oid = ObjectId("pipe", step.NodeId);
                        }
                        else if (string.Equals(type, "Nozzle", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(type, "POC", StringComparison.OrdinalIgnoreCase))
                        {
                            objectType = "POC";
                            oid = ObjectId("poc", step.NodeId);
                        }
                        else if (string.Equals(type, "Equipment", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(type, "EQP", StringComparison.OrdinalIgnoreCase))
                        {
                            objectType = "EQUIPMENT";
                            oid = ObjectId("equipment", step.NodeId);
                        }
                        else
                        {
                            objectType = string.IsNullOrEmpty(type) ? "NODE" : type.ToUpperInvariant();
                            oid = ObjectId("node", step.NodeId);
                        }

                        var mapped = NormalizeToSceneIds(oid, cache);
                        foreach (string mid in mapped)
                        {
                            sceneIds.Add(mid);
                            branchSceneIds.Add(mid);
                        }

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
                                length = step.Length,
                                sceneObjectIds = mapped
                            };
                        }

                        stepViews.Add(new
                        {
                            stepIndex = step.StepIndex,
                            objectId = oid,
                            objectType = objectType,
                            name = step.NodeName,
                            length = step.Length,
                            outletUsed = step.OutletUsed.HasValue ? step.OutletUsed.Value.ToString("D") : null,
                            sceneObjectIds = mapped
                        });

                        if (isPipe)
                        {
                            pipeIds.Add(step.NodeId.ToString("D"));
                            AppendPipeOverlay(cache, step.NodeId, oid, overlayGeometry, overlaySeen);
                            if (prevNode.HasValue)
                            {
                                edges.Add(new
                                {
                                    from = ObjectId("poc", prevNode.Value),
                                    to = oid,
                                    pipeId = step.NodeId.ToString("D"),
                                    branchIndex = b
                                });
                            }
                            prevPipe = step.NodeId;
                        }
                        else
                        {
                            if (objectType == "POC")
                                AppendPocOverlay(cache, step.NodeId, oid, overlayGeometry, overlaySeen);
                            if (prevPipe.HasValue)
                            {
                                edges.Add(new
                                {
                                    from = ObjectId("pipe", prevPipe.Value),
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
                    steps = stepViews,
                    sceneObjectIds = branchSceneIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                });
            }

            return new
            {
                traceId,
                startKey = startKey,
                startObjectId = results.Count > 0 && results[0] != null && results[0].StartNodeGUID != Guid.Empty
                    ? ObjectId("equipment", results[0].StartNodeGUID)
                    : null,
                nodeCount = nodes.Count,
                edgeCount = edges.Count,
                branchCount = branches.Count,
                nodes = nodes.Values.ToList(),
                edges,
                branches,
                visitedObjectIds = visited.ToList(),
                sceneObjectIds = sceneIds.ToList(),
                overlayGeometry,
                note = "Journey Replay는 Trace 경로입니다. Scene에 없는 Pipe는 overlayGeometry로 임시 표시합니다.",
                warnings,
                truncated = false
            };
        }

        private static void AppendPipeOverlay(
            IGraphCache cache, Guid pipeId, string oid,
            List<object> overlayGeometry, HashSet<string> overlaySeen)
        {
            if (cache == null || overlaySeen.Contains(oid))
                return;
            PipeData pipe;
            if (!cache.TryGetPipe(pipeId, out pipe) || pipe == null)
                return;
            Guid aId, bId;
            if (!TryPipeEnds(pipe, out aId, out bId))
                return;
            PocData aPoc, bPoc;
            if (!cache.TryGetPoc(aId, out aPoc) || aPoc == null)
                return;
            if (!cache.TryGetPoc(bId, out bPoc) || bPoc == null)
                return;
            if (IsNearZero(aPoc.PosX, aPoc.PosY, aPoc.PosZ) || IsNearZero(bPoc.PosX, bPoc.PosY, bPoc.PosZ))
                return;
            overlaySeen.Add(oid);
            overlayGeometry.Add(new
            {
                objectId = oid,
                primitive = "cylinder",
                isApproximate = true,
                geometryQuality = "TraceOverlay",
                x1 = aPoc.PosX,
                y1 = aPoc.PosY,
                z1 = aPoc.PosZ,
                x2 = bPoc.PosX,
                y2 = bPoc.PosY,
                z2 = bPoc.PosZ,
                diameterMm = pipe.PipeSizeMm > 0 ? pipe.PipeSizeMm : 50
            });
        }

        private static void AppendPocOverlay(
            IGraphCache cache, Guid pocId, string oid,
            List<object> overlayGeometry, HashSet<string> overlaySeen)
        {
            if (cache == null || overlaySeen.Contains(oid))
                return;
            PocData poc;
            if (!cache.TryGetPoc(pocId, out poc) || poc == null)
                return;
            if (IsNearZero(poc.PosX, poc.PosY, poc.PosZ))
                return;
            overlaySeen.Add(oid);
            overlayGeometry.Add(new
            {
                objectId = oid,
                primitive = "sphere",
                isApproximate = true,
                geometryQuality = "TraceOverlay",
                cx = poc.PosX,
                cy = poc.PosY,
                cz = poc.PosZ,
                radius = poc.Size > 0 ? Math.Max(20, poc.Size * 0.5) : 40
            });
        }

        public static object BuildSpaces(IGraphCache cache)
        {
            var list = cache.Spaces ?? (IReadOnlyList<SpaceZone>)new List<SpaceZone>();
            return new
            {
                db = cache.DbName,
                count = list.Count,
                trust = "unverified",
                note = "Space는 좌표 박스 참고용입니다. 건축 룸 경계라고 단정하지 않습니다.",
                spaces = list.Take(2000).Select(s => new
                {
                    name = s.SpaceName,
                    objectId = "space:" + (s.SpaceName ?? ""),
                    posX = s.PositionX,
                    posY = s.PositionY,
                    posZ = s.PositionZ,
                    sizeX = s.SizeX,
                    sizeY = s.SizeY,
                    sizeZ = s.SizeZ,
                    geometryQuality = "SpaceBoxReference",
                    isApproximate = true
                }).ToList()
            };
        }

        public static object BuildChangeRadar(IGraphCache cache, DateTime? since, int limit)
        {
            if (limit < 1) limit = 200;
            if (limit > 2000) limit = 2000;
            var rows = new List<object>();
            foreach (var pipe in cache.EnumeratePipes())
            {
                if (pipe == null || !pipe.OpTime.HasValue)
                    continue;
                if (since.HasValue && pipe.OpTime.Value < since.Value)
                    continue;
                rows.Add(new
                {
                    objectId = ObjectId("pipe", pipe.PipeId),
                    sourceId = pipe.PipeId.ToString("D"),
                    utility = pipe.UtilityName,
                    length = pipe.Length,
                    diameterInnerMm = pipe.PipeSizeMm,
                    userName = pipe.UserName,
                    companyName = pipe.CompanyName,
                    opTime = pipe.OpTime.Value.ToString("yyyy-MM-dd HH:mm"),
                    source = "pipe-optime"
                });
                if (rows.Count >= limit)
                    break;
            }
            return new
            {
                db = cache.DbName,
                mode = "source-optime",
                note = "GraphCache generation Diff가 아니라 Pipe.OpTime 메타데이터입니다. Snapshot 비교는 후속.",
                since = since.HasValue ? since.Value.ToString("yyyy-MM-dd") : null,
                count = rows.Count,
                truncated = rows.Count >= limit,
                changes = rows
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
                if (n == null) continue;
                if (n.Type != NodeType.Equipment && n.Type != NodeType.Unknown)
                    continue;
                if (IsMainSub1(n.Sub1Name))
                    return n;
                if (best == null)
                    best = n;
            }
            return best ?? nodes[0];
        }

        public static string BuildReviewHtml(
            string title,
            object sceneSummary,
            object traceSummary,
            IList<object> notes,
            string cacheLabel)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"ko\"><head><meta charset=\"utf-8\"/><title>");
            sb.Append(Html(title));
            sb.Append("</title><style>body{font-family:sans-serif;margin:24px;color:#111}");
            sb.Append("pre{background:#f6f7f9;padding:12px;border-radius:8px;overflow:auto}");
            sb.Append(".chip{display:inline-block;padding:4px 8px;border:1px solid #ccc;border-radius:999px;margin-right:6px}");
            sb.Append("</style></head><body>");
            sb.Append("<h1>").Append(Html(title)).Append("</h1>");
            sb.Append("<p class=\"chip\">Offline Review Pack</p>");
            sb.Append("<p class=\"chip\">").Append(Html(cacheLabel ?? "")).Append("</p>");
            sb.Append("<p>좌표·형상은 근사/미검증일 수 있습니다. Clash·설계완료율로 해석하지 마세요.</p>");
            sb.Append("<h2>Scene</h2><pre>");
            sb.Append(Html(Newtonsoft.Json.JsonConvert.SerializeObject(sceneSummary, Newtonsoft.Json.Formatting.Indented)));
            sb.Append("</pre><h2>Trace</h2><pre>");
            sb.Append(Html(Newtonsoft.Json.JsonConvert.SerializeObject(traceSummary, Newtonsoft.Json.Formatting.Indented)));
            sb.Append("</pre><h2>Notes</h2><pre>");
            sb.Append(Html(Newtonsoft.Json.JsonConvert.SerializeObject(notes, Newtonsoft.Json.Formatting.Indented)));
            sb.Append("</pre><p>Generated ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private static string Html(string s)
        {
            if (s == null) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private static TwinHealthIssue Issue(
            string code, string severity, string objectId,
            string titleKo, string titleZh, string msgKo, string msgZh)
        {
            return new TwinHealthIssue
            {
                Code = code,
                Severity = severity,
                ObjectId = objectId,
                TitleKo = titleKo,
                TitleZh = titleZh,
                MessageKo = msgKo,
                MessageZh = msgZh,
                ReadinessOnly = true
            };
        }

        private sealed class TwinHealthIssue
        {
            [Newtonsoft.Json.JsonProperty("code")]
            public string Code { get; set; }
            [Newtonsoft.Json.JsonProperty("severity")]
            public string Severity { get; set; }
            [Newtonsoft.Json.JsonProperty("objectId")]
            public string ObjectId { get; set; }
            [Newtonsoft.Json.JsonProperty("titleKo")]
            public string TitleKo { get; set; }
            [Newtonsoft.Json.JsonProperty("titleZh")]
            public string TitleZh { get; set; }
            [Newtonsoft.Json.JsonProperty("messageKo")]
            public string MessageKo { get; set; }
            [Newtonsoft.Json.JsonProperty("messageZh")]
            public string MessageZh { get; set; }
            [Newtonsoft.Json.JsonProperty("readinessOnly")]
            public bool ReadinessOnly { get; set; }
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

            // One pass: parent → children (avoid repeated full scans semantics; still O(N) once).
            foreach (var node in cache.EnumerateNodes())
            {
                if (node == null || node.ParentInstanceId == Guid.Empty)
                    continue;
                if (node.ParentInstanceId == root || node.ParentInstanceId == equipment.InstanceId)
                    set.Add(node.InstanceId);
            }
            return set;
        }

        private static int CountConnectedEnds(PipeData pipe)
        {
            if (pipe == null || pipe.Endpoints == null)
                return 0;
            int n = 0;
            foreach (var ep in pipe.Endpoints)
            {
                if (ep != null && ep.NormalizedTarget.HasValue && ep.NormalizedTarget.Value != Guid.Empty)
                    n++;
            }
            return n;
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
            return Math.Abs(x) < NearZeroEps && Math.Abs(y) < NearZeroEps && Math.Abs(z) < NearZeroEps;
        }

        /// <summary>
        /// DDW: Outlet=connected_poc_id 해석 결과. S5D outlet 열과 동일 역할.
        /// Outlet이 비어도 배관 endpoint NormalizedTarget이 이 POC면 연결로 본다.
        /// </summary>
        private static bool IsPocLinked(
            IGraphCache cache,
            PocData poc,
            Dictionary<Guid, PipeData> pipeMap)
        {
            if (poc == null)
                return false;
            if (poc.Outlet.HasValue && poc.Outlet.Value != Guid.Empty)
                return true;
            Guid pipeId;
            if (cache != null && cache.TryFindPipeIdByOutlet(poc.InstanceId, out pipeId) && pipeId != Guid.Empty)
                return true;
            if (pipeMap == null)
                return false;
            foreach (var kv in pipeMap)
            {
                var pipe = kv.Value;
                if (pipe == null || pipe.Endpoints == null)
                    continue;
                for (int i = 0; i < pipe.Endpoints.Count; i++)
                {
                    var ep = pipe.Endpoints[i];
                    if (ep == null || !ep.NormalizedTarget.HasValue)
                        continue;
                    if (ep.NormalizedTarget.Value == poc.InstanceId)
                        return true;
                }
            }
            return false;
        }

        private static bool IsLikelySparePocName(PocData poc)
        {
            if (poc == null)
                return false;
            string name = (poc.PocName ?? string.Empty) + " " + (poc.Tag ?? string.Empty);
            if (name.IndexOf("미사용", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("spare", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (name.IndexOf("unused", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }
    }
}
