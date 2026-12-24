using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine.ReverseTrace;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Diagnostics;
using PocTrace.Core.Models;
using PocTrace.Core.Enums;
using Serilog;

namespace PocTrace.Core.Engine.Cache
{
    public class GraphCacheManager : IGraphCache
    {
        // [필드 선언]
        private Dictionary<Guid, NodeInfo> _nodes;
        private Dictionary<string, NodeInfo> _nodesByTag;
        private Dictionary<string, List<Guid>> _nodeInstanceIdsByTag;
        private Dictionary<string, NodeInfo> _nodesByBimId;
        private Dictionary<long, NodeInfo> _nodesByInstanceNumericId;
        private Dictionary<string, List<Guid>> _nodeIdsByConstructionCode;
        private Dictionary<Guid, List<Guid>> _childOwnerIdsByParent;
        private ReverseGraphIndex _reverseGraphIndex;

        private Dictionary<Guid, PocData> _pocs;
        private Dictionary<Guid, List<PocData>> _pocsByOwner; // OwnerID 검색용 인덱스

        private Dictionary<Guid, PipeData> _pipes;
        private Dictionary<Guid, TakeoffData> _takeoffs;
        private Dictionary<Guid, TakeoffData> _takeoffsByPoc;
        private Dictionary<Guid, PocData> _damperPocById;
        private Dictionary<Guid, List<PocData>> _damperPocsByOutlet;
        private Dictionary<Guid, Guid> _outletToPipeId;
        private Dictionary<Guid, DynamicPropertiesData> _dynamicProperties;
        private List<SpaceZone> _spaces = new List<SpaceZone>();
        private Dictionary<string, HashSet<string>> _compatibleUtilityNames =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Guid> _utilityIdByName =
            new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> EmptyUtilityMaps =
            new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, HashSet<string>> EmptyCompatibleNames =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        public bool IsInitialized { get; private set; }

        public IReadOnlyList<SpaceZone> Spaces
        {
            get { return _spaces ?? new List<SpaceZone>(); }
        }

        public IReadOnlyDictionary<string, HashSet<string>> CompatibleUtilityNames
        {
            get { return _compatibleUtilityNames ?? EmptyCompatibleNames; }
        }

        /// <summary>같은 끝점 대상에 먼저 등록된 배관만 남긴 뒤 무시한 횟수.</summary>
        public int OutletIndexCollisions { get; private set; }

        // 멤버 변수
        public string DbName { get; private set; } = ""; // 초기값       

        // [Fix] 인터페이스 멤버 구현 (public getter 필수)
        // [Type Update]
        public Dictionary<string, Dictionary<string, Dictionary<string, string>>> UtilityMaps { get; private set; }
            = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);

        // [수정] Initialize 메서드 (누락된 로직 복원 완료)
        public void Initialize(
			string dbName,
            IEnumerable<NodeInfo> nodes,
            IEnumerable<PocData> pocs,
            IEnumerable<PipeData> pipes,
            IEnumerable<TakeoffData> takeoffs,
            IEnumerable<DynamicPropertiesData> dynamicProperties,
            Dictionary<string, Dictionary<string, Dictionary<string, string>>> utMaps,
            bool buildReverseGraphIndex = true,
            IProgress<string> progress = null)
        {
            ReleaseMemory();
            try
            {
            Mark(progress, "Initialize.Start", "Initializing Graph...");
            Log.Information("🔵 [Cache] Initialize Started.");

            var nodeList = Materialize(nodes);
            var pocList = Materialize(pocs);
            var pipeList = Materialize(pipes);
            var takeoffList = Materialize(takeoffs);
            var dynList = Materialize(dynamicProperties);

            int nodeCapacity = Math.Max(16, nodeList.Count);
            int pocCapacity = Math.Max(16, pocList.Count);
            int pipeCapacity = Math.Max(16, pipeList.Count);
            int takeoffCapacity = Math.Max(16, takeoffList.Count);
            int dynCapacity = Math.Max(16, dynList.Count);

            Mark(progress, "Initialize.Materialized", "Initializing Graph: sizing indexes",
                "db=" + (dbName ?? "")
                + " nodes=" + nodeList.Count
                + " pocs=" + pocList.Count
                + " pipes=" + pipeList.Count
                + " takeoffs=" + takeoffList.Count
                + " dyn=" + dynList.Count
                + " reverse=" + buildReverseGraphIndex);

            // 연속된 큰 배열을 잡기 전에 LOH를 한 번 압축한다.
            MemoryLoadLog.CompactForLargeAlloc("Initialize.BeforeDictionaries");

            // 1. Dictionaries 초기화 (capacity hint → Resize/OOM 완화)
            Mark(progress, "Initialize.Dict.Nodes", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodes = new Dictionary<Guid, NodeInfo>(nodeCapacity);
            Mark(progress, "Initialize.Dict.NodesByTag", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodesByTag = new Dictionary<string, NodeInfo>(nodeCapacity, StringComparer.OrdinalIgnoreCase);
            Mark(progress, "Initialize.Dict.NodeIdsByTag", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodeInstanceIdsByTag = new Dictionary<string, List<Guid>>(nodeCapacity, StringComparer.OrdinalIgnoreCase);
            Mark(progress, "Initialize.Dict.NodesByBimId", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodesByBimId = new Dictionary<string, NodeInfo>(nodeCapacity, StringComparer.OrdinalIgnoreCase);
            Mark(progress, "Initialize.Dict.NodesByNumericId", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodesByInstanceNumericId = new Dictionary<long, NodeInfo>(nodeCapacity);
            Mark(progress, "Initialize.Dict.NodesByConstruction", "Initializing Graph: nodes", "cap=" + nodeCapacity);
            _nodeIdsByConstructionCode = new Dictionary<string, List<Guid>>(nodeCapacity, StringComparer.OrdinalIgnoreCase);
            Mark(progress, "Initialize.Dict.ComboChildren", "Initializing Graph: combo", "cap=" + nodeCapacity);
            _childOwnerIdsByParent = new Dictionary<Guid, List<Guid>>(Math.Max(16, nodeCapacity / 8));

            this.DbName = dbName;
            this.UtilityMaps = utMaps ?? new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();

            int duplicateCount = 0;
            int damperUpdateCount = 0;
            int comboChildLinks = 0;

            // 2. Nodes 로딩 및 인덱싱 (Damper 우선순위 로직 포함)
            foreach (var node in nodeList)
            {
                // [Logic A] 신규 노드 추가
                if (!_nodes.ContainsKey(node.InstanceId))
                {
                    _nodes.Add(node.InstanceId, node);

                    // [복구] Tag 인덱스 추가
                    if (!string.IsNullOrEmpty(node.Tag))
                    {
                        if (!_nodesByTag.ContainsKey(node.Tag))
                            _nodesByTag.Add(node.Tag, node);
                        IndexNodeTag(node.Tag, node.InstanceId);
                    }

                    IndexNodeLookupKeys(node);
                    if (IndexComboChild(node))
                        comboChildLinks++;
                }
                // [Logic B] 중복 발생 시 (Damper 우선순위 처리)
                else
                {
                    var existing = _nodes[node.InstanceId];

                    // [중요 수정] 방어 로직 강화
                    // 1. 기존 것이 Damper라면, 절대로 덮어쓰지 않는다. (Nozzle이 와도 무시)
                    if (existing.Type == NodeType.Damper)
                    {
                        // Damper 유지. 아무것도 하지 않음.
                        continue;
                    }

                    // 2. 기존 것이 Damper가 아니고, 새 것이 Damper라면 -> 덮어쓴다 (승격)
                    if (existing.Type != NodeType.Damper && node.Type == NodeType.Damper)
                    {
                        // 메인 저장소 업데이트
                        _nodes[node.InstanceId] = node;

                        // [복구] Tag 인덱스도 업데이트
                        if (!string.IsNullOrEmpty(node.Tag))
                        {
                            _nodesByTag[node.Tag] = node;
                            IndexNodeTag(node.Tag, node.InstanceId);
                        }

                        IndexNodeLookupKeys(node);
                        if (IndexComboChild(node))
                            comboChildLinks++;

                        damperUpdateCount++;
                        Log.Debug("   -> [Update] Replaced Node '{Tag}' with Damper Type.", node.Tag);
                    }
                    duplicateCount++;
                }
            }
            Log.Information(
                "   -> Nodes Loaded: {Count:N0} (Updates: {Upd}, Duplicates Ignored: {Dup}, ComboChildLinks: {Combo})",
                _nodes.Count, damperUpdateCount, duplicateCount, comboChildLinks);

            // 3. POCs 초기화 — 단일 패스 (ToDictionary+GroupBy 이중 적재 방지)
            try
            {
                Mark(progress, "Initialize.Dict.Pocs", "Initializing Graph: pocs", "cap=" + pocCapacity);
                _pocs = new Dictionary<Guid, PocData>(pocCapacity);
                _pocsByOwner = new Dictionary<Guid, List<PocData>>(Math.Max(16, pocCapacity / 4));
                foreach (var poc in pocList)
                {
                    _pocs[poc.InstanceId] = poc;
                    List<PocData> ownerList;
                    if (!_pocsByOwner.TryGetValue(poc.OwnerId, out ownerList))
                    {
                        ownerList = new List<PocData>();
                        _pocsByOwner[poc.OwnerId] = ownerList;
                    }
                    ownerList.Add(poc);
                }

                Log.Information("   -> POCs Loaded: {Count:N0}. PocGroups(Owners): {Groups:N0}", _pocs.Count, _pocsByOwner.Count);
                BuildDamperPocIndex(pocList);
            }
            catch (Exception ex)
            {
                MemoryLoadLog.Fail("Initialize.Pocs", ex);
                Log.Error(ex, "🔥 Error building POC Dictionary. Check for duplicate POC InstanceIDs!");
                throw;
            }

            // 4. Pipes 초기화 — capacity hint + outlet 인덱스 단일 패스
            Mark(progress, "Initialize.Dict.Pipes", "Initializing Graph: pipes", "cap=" + pipeCapacity);
            _pipes = new Dictionary<Guid, PipeData>(pipeCapacity);
            foreach (var pipe in pipeList)
                _pipes[pipe.PipeId] = pipe;

            int outletCollisions;
            Mark(progress, "Initialize.OutletIndex", "Initializing Graph: pipe outlets", "pipes=" + pipeList.Count);
            _outletToPipeId = BuildOutletToPipeIndex(pipeList, out outletCollisions);
            OutletIndexCollisions = outletCollisions;
            Log.Information(
                "   -> Pipes Loaded: {Count:N0}, OutletIndex: {Outlets:N0}, OutletCollisions: {Collisions:N0}",
                _pipes.Count, _outletToPipeId.Count, outletCollisions);

            // 5. Takeoffs 초기화
            Mark(progress, "Initialize.Dict.Takeoffs", "Initializing Graph: takeoffs", "cap=" + takeoffCapacity);
            _takeoffs = new Dictionary<Guid, TakeoffData>(takeoffCapacity);
            _takeoffsByPoc = new Dictionary<Guid, TakeoffData>(takeoffCapacity);
            foreach (var takeoff in takeoffList)
            {
                _takeoffs[takeoff.TakeoffId] = takeoff;
                if (takeoff.PocId != Guid.Empty)
                    _takeoffsByPoc[takeoff.PocId] = takeoff;
            }
            Log.Information("   -> Takeoffs Loaded: {Count:N0}", _takeoffs.Count);

            // 6. dynamicProperties 초기화 (중복 PointID 처리)
            Mark(progress, "Initialize.Dict.DynProps", "Initializing Graph: dynamic properties", "cap=" + dynCapacity);
            _dynamicProperties = new Dictionary<Guid, DynamicPropertiesData>(dynCapacity);
            foreach (var dp in dynList)
            {
                DynamicPropertiesData first;
                if (!_dynamicProperties.TryGetValue(dp.PointID, out first))
                {
                    _dynamicProperties[dp.PointID] = dp;
                    continue;
                }
                // S5D 속성 로그는 한 OWNERID에 여러 행이 있고, 앞 행에 HookupNumber가 비어 있을 수 있다.
                if (string.IsNullOrWhiteSpace(first.HookupNumber)) first.HookupNumber = dp.HookupNumber;
                if (string.IsNullOrWhiteSpace(first.PipeNumber)) first.PipeNumber = dp.PipeNumber;
                if (string.IsNullOrWhiteSpace(first.PocNo)) first.PocNo = dp.PocNo;
                if (string.IsNullOrWhiteSpace(first.ConnectorUse)) first.ConnectorUse = dp.ConnectorUse;
            }
            Log.Information("   -> Dynamic Properties Loaded: {Count:N0}", _dynamicProperties.Count);

            if (buildReverseGraphIndex)
            {
                Mark(progress, "Initialize.ReverseIndex", "Initializing Graph: reverse index");
                _reverseGraphIndex = ReverseGraphIndex.Build(this);
                Log.Information("   -> ReverseGraphIndex built targets={Targets}", _reverseGraphIndex.TargetCount);
                MemoryLoadLog.Stage("Initialize.ReverseIndex.Done", "targets=" + _reverseGraphIndex.TargetCount);
            }
            else
            {
                _reverseGraphIndex = null;
                Log.Information("   -> ReverseGraphIndex skipped (buildReverseGraphIndex=false)");
                MemoryLoadLog.Stage("Initialize.ReverseIndex.Skipped");
            }

            IsInitialized = true;
            MemoryLoadLog.Stage("Initialize.Complete", "db=" + (dbName ?? ""));
            Log.Information("✅ [Cache] Initialization Complete.");
            }
            catch (Exception ex)
            {
                // 실패한 큰 배열을 먼저 놓고 압축한 뒤 예외를 남긴다.
                // 그렇지 않으면 대화상자와 로그 한 줄조차 할당하지 못한다.
                ReleaseMemory();
                try { MemoryLoadLog.CompactForLargeAlloc("Initialize.Failed"); }
                catch { }
                MemoryLoadLog.Fail("Initialize", ex);
                try { Log.Error(ex, "[Cache] Initialize failed."); }
                catch { /* Serilog 할당이 OOM이면 디스크 단계 로그만 남긴다. */ }
                throw;
            }
        }

        private static void Mark(IProgress<string> progress, string stage, string label, string detail = null)
        {
            MemoryLoadLog.Stage(stage, detail);
            try { Log.Information("[Cache] {Stage} {Detail}", stage, detail ?? string.Empty); }
            catch { }
            try { progress?.Report(label); }
            catch { }
        }

        /// <summary>DB 라인 처리 후 Admin이 호출 — x2 로드 전 x1 메모리 해제.</summary>
        public void ReleaseMemory()
        {
            _nodes = null;
            _nodesByTag = null;
            _nodeInstanceIdsByTag = null;
            _nodesByBimId = null;
            _nodesByInstanceNumericId = null;
            _nodeIdsByConstructionCode = null;
            _childOwnerIdsByParent = null;
            _pocs = null;
            _pocsByOwner = null;
            _pipes = null;
            _takeoffs = null;
            _takeoffsByPoc = null;
            _damperPocById = null;
            _damperPocsByOutlet = null;
            _outletToPipeId = null;
            _dynamicProperties = null;
            _spaces = new List<SpaceZone>();
            _compatibleUtilityNames = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            _utilityIdByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            _reverseGraphIndex = null;
            UtilityMaps = EmptyUtilityMaps;
            IsInitialized = false;
            DbName = string.Empty;
        }

        private static List<T> Materialize<T>(IEnumerable<T> source)
        {
            if (source == null)
                return new List<T>();
            var list = source as List<T>;
            return list ?? source.ToList();
        }
        // Thread-Safe Read Operations (Dictionary 읽기는 Thread-Safe함)
        public bool TryGetNode(Guid instanceId, out NodeInfo node) => _nodes.TryGetValue(instanceId, out node);

        // [인터페이스 구현: 태그로 노드 찾기]
        public bool TryGetNodeByTag(string tag, out NodeInfo node)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                node = null;
                return false;
            }
            // 인덱스에서 조회 (O(1))
            return _nodesByTag.TryGetValue(tag, out node);
        }

        public bool TryGetPoc(Guid instanceId, out PocData poc) => _pocs.TryGetValue(instanceId, out poc);

        public bool TryGetPipe(Guid pipeId, out PipeData pipe) => _pipes.TryGetValue(pipeId, out pipe);

        public IEnumerable<PocData> GetPocsByOwner(Guid ownerId)
        {
            if (_pocsByOwner == null)
                return Enumerable.Empty<PocData>();

            List<PocData> own;
            _pocsByOwner.TryGetValue(ownerId, out own);

            List<Guid> children;
            if (_childOwnerIdsByParent == null
                || !_childOwnerIdsByParent.TryGetValue(ownerId, out children)
                || children == null
                || children.Count == 0)
            {
                return own ?? (IEnumerable<PocData>)Enumerable.Empty<PocData>();
            }

            // 콤비 부모: 본인 POC + 부속(parent_instance_id) POC
            var merged = new List<PocData>(
                (own != null ? own.Count : 0) + children.Count * 4);
            if (own != null)
                merged.AddRange(own);
            var seen = new HashSet<Guid>();
            if (own != null)
            {
                for (int i = 0; i < own.Count; i++)
                {
                    if (own[i] != null)
                        seen.Add(own[i].InstanceId);
                }
            }
            for (int c = 0; c < children.Count; c++)
            {
                List<PocData> childPocs;
                if (!_pocsByOwner.TryGetValue(children[c], out childPocs) || childPocs == null)
                    continue;
                for (int i = 0; i < childPocs.Count; i++)
                {
                    var poc = childPocs[i];
                    if (poc == null || !seen.Add(poc.InstanceId))
                        continue;
                    merged.Add(poc);
                }
            }
            return merged;
        }

        /// <summary>콤비 부속이면 부모 InstanceId, 아니면 본인.</summary>
        public Guid ResolveCompositeRoot(Guid ownerId)
        {
            if (ownerId == Guid.Empty || _nodes == null)
                return ownerId;
            NodeInfo node;
            if (!_nodes.TryGetValue(ownerId, out node) || node == null)
                return ownerId;
            Guid parent = node.ParentInstanceId;
            if (parent == Guid.Empty || parent == ownerId)
                return ownerId;
            // 1단 부모만 (DDW 콤비는 보통 1단). 부모가 캐시에 없으면 본인.
            NodeInfo parentNode;
            if (_nodes.TryGetValue(parent, out parentNode) && parentNode != null)
                return parent;
            return ownerId;
        }

        public NodeType GetNodeType(Guid instanceId)
        {
            if (_nodes.TryGetValue(instanceId, out var node))
                return node.Type;
            return NodeType.Unknown; // Default fallback
        }

        // [인터페이스 구현 추가]
        public string GetNodeName(Guid nodeId)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                // NodeInfo가 null일 경우 대비
                return node?.Name ?? "Unknown";
            }
            return "Unknown";
        }

        public string GetNodeTag(Guid nodeId)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                return node?.Tag ?? "Unknown";
            }
            return "Unknown";
        }

        // [Fix] GetPipe 구현
        public PipeData GetPipe(Guid pipeId)
        {
            _pipes.TryGetValue(pipeId, out var pipe);
            return pipe;
        }

        public bool TryGetTakeoff(Guid takeoffId, out TakeoffData takeoff)
        {
            if (_takeoffs == null)
            {
                takeoff = null;
                return false;
            }
            return _takeoffs.TryGetValue(takeoffId, out takeoff);
        }

        public bool TryGetTakeoffByPoc(Guid pocId, out TakeoffData takeoff)
        {
            takeoff = null;
            if (pocId == Guid.Empty || _takeoffsByPoc == null)
                return false;
            return _takeoffsByPoc.TryGetValue(pocId, out takeoff);
        }

        public bool TryFindPipeIdByOutlet(Guid outletId, out Guid pipeId)
        {
            if (_outletToPipeId != null && _outletToPipeId.TryGetValue(outletId, out pipeId))
                return true;

            pipeId = Guid.Empty;
            return false;
        }

        public bool TryGetConnectedDamperPoc(TakeoffData takeoff, out PocData damperPoc)
        {
            damperPoc = null;
            if (takeoff == null)
                return false;

            if (takeoff.PipeId != Guid.Empty && TryDamperPocOnPipe(takeoff.PipeId, out damperPoc))
                return true;

            Guid pipeFromTakeoff;
            if (TryFindPipeIdByOutlet(takeoff.TakeoffId, out pipeFromTakeoff)
                && pipeFromTakeoff != takeoff.PipeId
                && TryDamperPocOnPipe(pipeFromTakeoff, out damperPoc))
                return true;

            if (TryFirstDamperPocByOutlet(takeoff.TakeoffId, out damperPoc))
                return true;
            if (takeoff.PipeId != Guid.Empty && TryFirstDamperPocByOutlet(takeoff.PipeId, out damperPoc))
                return true;
            return false;
        }

        private void BuildDamperPocIndex(IList<PocData> pocs)
        {
            _damperPocById = new Dictionary<Guid, PocData>();
            _damperPocsByOutlet = new Dictionary<Guid, List<PocData>>();
            if (pocs == null || _nodes == null)
                return;

            for (int i = 0; i < pocs.Count; i++)
            {
                var poc = pocs[i];
                if (poc == null || poc.OwnerId == Guid.Empty)
                    continue;
                NodeInfo owner;
                if (!_nodes.TryGetValue(poc.OwnerId, out owner) || owner == null || owner.Type != NodeType.Damper)
                    continue;
                _damperPocById[poc.InstanceId] = poc;
                if (!poc.Outlet.HasValue || poc.Outlet.Value == Guid.Empty)
                    continue;
                List<PocData> list;
                if (!_damperPocsByOutlet.TryGetValue(poc.Outlet.Value, out list))
                {
                    list = new List<PocData>();
                    _damperPocsByOutlet[poc.Outlet.Value] = list;
                }
                list.Add(poc);
            }
        }

        private bool TryDamperPocOnPipe(Guid pipeId, out PocData damperPoc)
        {
            damperPoc = null;
            PipeData pipe;
            if (_pipes == null || !_pipes.TryGetValue(pipeId, out pipe) || pipe == null)
                return false;
            foreach (var target in PipeEndpointTraversal.ConnectedTargets(pipe))
            {
                PocData poc;
                if (_damperPocById != null && _damperPocById.TryGetValue(target, out poc) && poc != null)
                {
                    damperPoc = poc;
                    return true;
                }
            }
            return false;
        }

        private bool TryFirstDamperPocByOutlet(Guid outletId, out PocData damperPoc)
        {
            damperPoc = null;
            if (outletId == Guid.Empty || _damperPocsByOutlet == null)
                return false;
            List<PocData> list;
            if (!_damperPocsByOutlet.TryGetValue(outletId, out list) || list == null || list.Count == 0)
                return false;
            damperPoc = list[0];
            return damperPoc != null;
        }

        private static Dictionary<Guid, Guid> BuildOutletToPipeIndex(IList<PipeData> pipes, out int collisions)
        {
            collisions = 0;
            if (pipes == null || pipes.Count == 0)
                return new Dictionary<Guid, Guid>(16);

            int slots = 0;
            for (int i = 0; i < pipes.Count; i++)
            {
                var pipe = pipes[i];
                if (pipe != null && pipe.Endpoints != null)
                    slots += pipe.Endpoints.Count;
            }
            int capacity = slots < 16 ? 16 : slots;
            var index = new Dictionary<Guid, Guid>(capacity);

            for (int i = 0; i < pipes.Count; i++)
            {
                var pipe = pipes[i];
                if (pipe == null) continue;
                foreach (var target in PipeEndpointTraversal.ConnectedTargets(pipe))
                    RegisterOutlet(index, target, pipe.PipeId, ref collisions);
            }

            return index;
        }

        private static void RegisterOutlet(Dictionary<Guid, Guid> index, Guid outlet, Guid pipeId, ref int collisions)
        {
            if (outlet == Guid.Empty)
                return;

            if (!index.ContainsKey(outlet))
                index.Add(outlet, pipeId);
            else
                collisions++;
        }

        // [신규 추가] FindStartPocs 구현
        public IEnumerable<PocData> FindStartPocs(string equipTag, bool includePartialMatch = false)
        {
            if (string.IsNullOrWhiteSpace(equipTag))
                return Enumerable.Empty<PocData>();

            var nodeIds = MatchingNodeIds(equipTag, includePartialMatch);
            return CollectStartPocs(nodeIds);
        }

        public IEnumerable<PocData> FindStartPocsByConstructionCode(
            string constructionCode, bool includePartialMatch = false)
        {
            if (string.IsNullOrWhiteSpace(constructionCode))
                return Enumerable.Empty<PocData>();
            return CollectStartPocs(MatchingNodeIdsByConstruction(constructionCode.Trim(), includePartialMatch));
        }

        public IReadOnlyList<NodeInfo> FindNodesByTag(string equipTag, bool includePartialMatch = false)
        {
            var nodes = new List<NodeInfo>();
            foreach (var nodeId in MatchingNodeIds(equipTag, includePartialMatch))
            {
                NodeInfo node;
                if (_nodes != null && _nodes.TryGetValue(nodeId, out node) && node != null)
                    nodes.Add(node);
            }
            return nodes;
        }

        public IReadOnlyList<NodeInfo> FindNodesByConstructionCode(
            string constructionCode, bool includePartialMatch = false)
        {
            var nodes = new List<NodeInfo>();
            if (string.IsNullOrWhiteSpace(constructionCode))
                return nodes;
            foreach (var nodeId in MatchingNodeIdsByConstruction(constructionCode.Trim(), includePartialMatch))
            {
                NodeInfo node;
                if (_nodes != null && _nodes.TryGetValue(nodeId, out node) && node != null)
                    nodes.Add(node);
            }
            return nodes;
        }

        private List<PocData> CollectStartPocs(HashSet<Guid> nodeIds)
        {
            var result = new List<PocData>();
            var seen = new HashSet<Guid>();
            if (nodeIds == null)
                return result;
            foreach (var nodeId in nodeIds)
            {
                // GetPocsByOwner가 콤비 부속 POC까지 합친다.
                foreach (var poc in GetPocsByOwner(nodeId))
                {
                    if (poc == null || !seen.Add(poc.InstanceId))
                        continue;
                    result.Add(poc);
                }
            }
            return result;
        }

        private HashSet<Guid> MatchingNodeIds(string equipTag, bool includePartialMatch)
        {
            var nodeIds = new HashSet<Guid>();
            if (string.IsNullOrWhiteSpace(equipTag) || _nodeInstanceIdsByTag == null)
                return nodeIds;

            string tag = equipTag.Trim();
            List<Guid> exactIds;
            if (_nodeInstanceIdsByTag.TryGetValue(tag, out exactIds))
            {
                foreach (var id in exactIds)
                    nodeIds.Add(id);
            }

            if (!includePartialMatch)
                return nodeIds;

            foreach (var kv in _nodeInstanceIdsByTag)
            {
                if (kv.Key.IndexOf(',') < 0)
                    continue;

                bool tokenMatched = kv.Key
                    .Split(',')
                    .Any(t => string.Equals(t.Trim(), tag, StringComparison.OrdinalIgnoreCase));
                if (!tokenMatched)
                    continue;
                foreach (var id in kv.Value)
                    nodeIds.Add(id);
            }
            return nodeIds;
        }

        private void IndexNodeTag(string tag, Guid instanceId)
        {
            if (!_nodeInstanceIdsByTag.TryGetValue(tag, out var ids))
            {
                ids = new List<Guid>();
                _nodeInstanceIdsByTag[tag] = ids;
            }

            if (!ids.Contains(instanceId))
                ids.Add(instanceId);
        }

        private void IndexNodeLookupKeys(NodeInfo node)
        {
            if (node == null) return;

            if (!string.IsNullOrWhiteSpace(node.BimId))
            {
                string bimKey = node.BimId.Trim();
                if (!_nodesByBimId.ContainsKey(bimKey))
                    _nodesByBimId[bimKey] = node;
            }

            if (node.InstanceNumericId != 0)
            {
                if (!_nodesByInstanceNumericId.ContainsKey(node.InstanceNumericId))
                    _nodesByInstanceNumericId[node.InstanceNumericId] = node;
            }

            if (!string.IsNullOrWhiteSpace(node.ConstructionCode) && _nodeIdsByConstructionCode != null)
            {
                string code = node.ConstructionCode.Trim();
                List<Guid> ids;
                if (!_nodeIdsByConstructionCode.TryGetValue(code, out ids))
                {
                    ids = new List<Guid>();
                    _nodeIdsByConstructionCode[code] = ids;
                }
                if (!ids.Contains(node.InstanceId))
                    ids.Add(node.InstanceId);
            }
        }

        private bool IndexComboChild(NodeInfo node)
        {
            if (node == null || node.ParentInstanceId == Guid.Empty || _childOwnerIdsByParent == null)
                return false;
            if (node.ParentInstanceId == node.InstanceId)
                return false;
            List<Guid> kids;
            if (!_childOwnerIdsByParent.TryGetValue(node.ParentInstanceId, out kids))
            {
                kids = new List<Guid>();
                _childOwnerIdsByParent[node.ParentInstanceId] = kids;
            }
            if (kids.Contains(node.InstanceId))
                return false;
            kids.Add(node.InstanceId);
            return true;
        }

        private HashSet<Guid> MatchingNodeIdsByConstruction(string code, bool includePartialMatch)
        {
            var nodeIds = new HashSet<Guid>();
            if (string.IsNullOrWhiteSpace(code) || _nodeIdsByConstructionCode == null)
                return nodeIds;

            List<Guid> exact;
            if (_nodeIdsByConstructionCode.TryGetValue(code, out exact) && exact != null)
            {
                for (int i = 0; i < exact.Count; i++)
                    nodeIds.Add(exact[i]);
            }

            if (!includePartialMatch)
                return nodeIds;

            foreach (var kv in _nodeIdsByConstructionCode)
            {
                if (kv.Key == null)
                    continue;
                if (kv.Key.IndexOf(code, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                for (int i = 0; i < kv.Value.Count; i++)
                    nodeIds.Add(kv.Value[i]);
            }
            return nodeIds;
        }

        public bool TryGetNodeByBimId(string bimId, out NodeInfo node)
        {
            node = null;
            if (string.IsNullOrWhiteSpace(bimId))
                return false;
            return _nodesByBimId.TryGetValue(bimId.Trim(), out node);
        }

        public bool TryGetNodeByInstanceNumericId(long instanceNumericId, out NodeInfo node)
        {
            node = null;
            if (instanceNumericId == 0)
                return false;
            return _nodesByInstanceNumericId.TryGetValue(instanceNumericId, out node);
        }

        public ReverseGraphIndex GetReverseGraphIndex()
        {
            if (_reverseGraphIndex == null && IsInitialized)
            {
                MemoryLoadLog.Stage("ReverseGraphIndex.Build");
                try
                {
                    _reverseGraphIndex = ReverseGraphIndex.Build(this);
                }
                catch (Exception ex)
                {
                    try { MemoryLoadLog.CompactForLargeAlloc("ReverseGraphIndex.Failed"); }
                    catch { }
                    MemoryLoadLog.Fail("ReverseGraphIndex.Build", ex);
                    throw;
                }

                MemoryLoadLog.Stage("ReverseGraphIndex.Done", "targets=" + _reverseGraphIndex.TargetCount);
                try { Log.Information("[Cache] ReverseGraphIndex built (lazy) targets={Targets}", _reverseGraphIndex.TargetCount); }
                catch { }
            }
            return _reverseGraphIndex;
        }

        /// <summary>
        /// 읽기 클라이언트용. Initialize(..., buildReverseGraphIndex: false) 이후,
        /// 호출자가 원본 리스트 참조를 놓은 다음 호출한다. 캐시 파일 형식은 바꾸지 않는다.
        /// </summary>
        public void BuildReverseIndexAfterInputsReleased(IProgress<string> progress = null)
        {
            if (!IsInitialized)
                return;

            MemoryLoadLog.CompactForLargeAlloc("Graph.BeforeReverseIndex");
            try { progress?.Report("Initializing Graph: reverse index"); }
            catch { }
            GetReverseGraphIndex();
        }

        // [New] 구현
        public NodeInfo GetNode(Guid nodeId)
        {
            _nodes.TryGetValue(nodeId, out var node);
            return node;
        }

        public IEnumerable<PocData> EnumeratePocs()
        {
            if (_pocs == null || _pocs.Count == 0)
                return Enumerable.Empty<PocData>();
            return _pocs.Values;
        }

        public IEnumerable<TakeoffData> EnumerateTakeoffs()
        {
            if (_takeoffs == null || _takeoffs.Count == 0)
                return Enumerable.Empty<TakeoffData>();
            return _takeoffs.Values;
        }

        public IEnumerable<PipeData> EnumeratePipes()
        {
            if (_pipes == null || _pipes.Count == 0)
                return Enumerable.Empty<PipeData>();
            return _pipes.Values;
        }

        public IEnumerable<NodeInfo> EnumerateNodes()
        {
            if (_nodes == null || _nodes.Count == 0)
                return Enumerable.Empty<NodeInfo>();
            return _nodes.Values;
        }

        public PocData GetPoc(Guid pocId)
        {
            _pocs.TryGetValue(pocId, out var poc);
            return poc;
        }

        public string GetSubdivision1(Guid nodeId)
        {
            // _nodes 딕셔너리에서 nodeId로 검색 후 Subdivision1 반환
            if (_nodes != null && _nodes.TryGetValue(nodeId, out var node))
            {
                return node.Sub1Name;
            }
            return null; // 못 찾으면 null 반환
        }
        public string GetSubdivision2(Guid nodeId)
        {
            // _nodes 딕셔너리에서 nodeId로 검색 후 Subdivision2 반환
            if (_nodes != null && _nodes.TryGetValue(nodeId, out var node))
            {
                return node.Sub2Name;
            }
            return null; // 못 찾으면 null 반환
        }
        public string GetQCode(Guid nodeId)
        {
            // _nodes 딕셔너리에서 nodeId로 검색 후 Subdivision2 반환
            if (_nodes != null && _nodes.TryGetValue(nodeId, out var node))
            {
                return node.QCode;
            }
            return null; // 못 찾으면 null 반환
        }
        public string GetDivision(Guid nodeId)
        {
            var ret = string.Empty;
            // _nodes 딕셔너리에서 nodeId로 검색 후 Subdivision2 반환
            if (_nodes != null && _nodes.TryGetValue(nodeId, out var node))
            {
                switch (node.Division) 
                {
                    case 0: ret = "Equipment"; break;
                    case 1: ret = "PlumbingComponent"; break; //Nozzle
                    case 2: ret = "MEP"; break; //Others
                    case 3: ret = "MEP"; break; //Fitting
                    case 4: ret = "MEP"; break; //Damper
                }
            }
            return ret; // 못 찾으면 null 반환
        }
                public string GetHookupNumber(Guid id)
        {
            var ret = string.Empty;
            // _nodes 딕셔너리에서 nodeId로 검색 후 Subdivision2 반환
            if (_dynamicProperties != null && _dynamicProperties.TryGetValue(id, out var huNumber))
            {
                return huNumber.HookupNumber; // 못 찾으면 null 반환
            }
            return ""; // 못 찾으면 null 반환
        }

        // [신규] DynamicPropertiesData 조회 (PocNo=PocID, ConnectorUse=POC InstanceId)
        public void SetSpaces(IEnumerable<SpaceZone> spaces)
        {
            _spaces = spaces == null
                ? new List<SpaceZone>()
                : (spaces as List<SpaceZone> ?? spaces.ToList());
        }

        public void SetUtilityCompatible(IEnumerable<UtilityCompatiblePair> pairs)
        {
            _compatibleUtilityNames = UtMapAlias.BuildCompatibleNames(pairs);
            _utilityIdByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            if (pairs == null)
                return;
            foreach (var pair in pairs)
            {
                if (pair == null)
                    continue;
                RememberUtilityId(pair.UtilityNameA, pair.UtilityIdA);
                RememberUtilityId(pair.UtilityNameB, pair.UtilityIdB);
            }
        }

        public bool TryGetUtilityIdByName(string utilityName, out Guid utilityId)
        {
            utilityId = Guid.Empty;
            if (string.IsNullOrWhiteSpace(utilityName) || _utilityIdByName == null)
                return false;
            return _utilityIdByName.TryGetValue(utilityName.Trim(), out utilityId)
                && utilityId != Guid.Empty;
        }

        private void RememberUtilityId(string name, Guid id)
        {
            if (string.IsNullOrWhiteSpace(name) || id == Guid.Empty)
                return;
            string key = name.Trim();
            if (!_utilityIdByName.ContainsKey(key))
                _utilityIdByName[key] = id;
        }

        public DynamicPropertiesData GetDynamicProperties(Guid ownerId)
        {
            if (_dynamicProperties != null && _dynamicProperties.TryGetValue(ownerId, out var dp))
            {
                return dp;
            }
            return null;
        }
    }
}