using System;
using System.Collections.Generic;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Infrastructure.Data
{
    public sealed class DdwLoadDiagnostics
    {
        public int ModelPocCount;
        public int PipeOwnedPocCount;
        public int ConnectedCount;
        public int UnconnectedCount;
        public int DanglingCount;
        public int PipesWithFourOrMore;
        public int MaxEndpoints;
        public int DuplicateConnectionOrders;
        public int UnknownNodesEmitted;
        public int SkippedBimYn1;
        public int SkippedArchitecture;
        public int SkippedOutsidePipes;
        public int UnknownVocabulary;
        public int ModuleChildrenSkipped;
        public int DeletedRowsSkipped;
        public int TakeoffCount;
        public int AttributeDuplicates;
        public int PipeNumberAttributes;
        public List<string> UnknownSamples = new List<string>();
    }

    public sealed class DdwModelRow
    {
        public Guid InstanceId { get; set; }
        public string Name { get; set; }
        /// <summary>TB_MODELTEMPLATES.DISPLAY_NM (카탈로그명). Cap·QCode에 사용.</summary>
        public string DisplayNm { get; set; }
        public string Tag { get; set; }
        public string ConstructionCode { get; set; }
        public string BimId { get; set; }
        public int? ModelType { get; set; }
        public int? CompositeYn { get; set; }
        public Guid? ParentInstanceId { get; set; }
        public string FamilyKey { get; set; }
        public int? BimYn { get; set; }
        public int? DivisionType { get; set; }
        public string DivisionName { get; set; }
        public string Sub1Name { get; set; }
        public string Sub2Name { get; set; }
        public int? Sub1DivisionType { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public long Pz { get; set; }
        public int OperationType { get; set; }
    }

    public sealed class DdwPocRow
    {
        public Guid InstanceId { get; set; }
        public Guid OwnerInstanceId { get; set; }
        public Guid? ConnectedPocId { get; set; }
        public int? OwnerType { get; set; }
        public int ConnectionOrder { get; set; }
        public int PocShape { get; set; }
        public double? Diameter { get; set; }
        public double? Width { get; set; }
        public double? TemplateDiameter { get; set; }
        public double? TemplateWidth { get; set; }
        public string InstanceUtilityName { get; set; }
        public string TemplateUtilityName { get; set; }
        public string InstanceUtilityGroupName { get; set; }
        public string TemplateUtilityGroupName { get; set; }
        public string PocTemplateName { get; set; }
        public string Memo { get; set; }
        public string Tag { get; set; }
        public string ConnectionTag { get; set; }
        public double PosX { get; set; }
        public double PosY { get; set; }
        public double PosZ { get; set; }
        public int OperationType { get; set; }
        public Guid? TargetInstanceId { get; set; }
        public int? TargetOwnerType { get; set; }
        public Guid? TargetOwnerInstanceId { get; set; }
    }

    public sealed class DdwPipeRow
    {
        public Guid InstanceId { get; set; }
        public int PipeType { get; set; }
        public double Length { get; set; }
        public string UtilityName { get; set; }
        public DateTime? OpTime { get; set; }
        public string UserName { get; set; }
        public string CompanyName { get; set; }
        public string LoginId { get; set; }
        public string Tag { get; set; }
        public double? PipeSizeMm { get; set; }
        public int OperationType { get; set; }
    }

    public sealed class DdwAttributeRow
    {
        public Guid OwnerId { get; set; }
        public string Name { get; set; }
        public string Value { get; set; }
        public int OperationType { get; set; }
    }

    /// <summary>
    /// DDW 행을 표준 DTO로 정규화한다. SQL 예외로 프로파일을 바꾸지 않는다.
    /// </summary>
    public static class DdwGraphNormalizer
    {
        public const int ModelOwnerType = 768;
        public const int PipeOwnerType = 256; // 보류. 날배관은 poc_template_id = 0 만 본다.
        public const int TakeoffPipeType = 17301768;
        public const int SquarePocShape = 1312;
        public const string ElementIdNumberAttribute = "Element ID_Number";
        public const string ModuleInfoAttribute = "__MODULE_INFO";

        public static GraphLoadBundle Build(
            IEnumerable<DdwModelRow> models,
            IEnumerable<DdwPocRow> modelPocs,
            IEnumerable<DdwPocRow> pipePocs,
            IEnumerable<DdwPipeRow> pipes,
            IEnumerable<DdwAttributeRow> attributes)
        {
            var diag = new DdwLoadDiagnostics();
            var elementIds = new Dictionary<Guid, string>();
            var props = new Dictionary<Guid, DynamicPropertiesData>();
            var modules = new Dictionary<Guid, string>();
            var tags = new Dictionary<Guid, string>();
            var constructions = new Dictionary<Guid, string>();
            var connectionTags = new Dictionary<Guid, string>();
            var bimDesignInfos = new Dictionary<Guid, string>();
            var hookups = new List<DynamicPropertiesData>();
            AbsorbAttributes(attributes, elementIds, modules, tags, constructions, connectionTags, bimDesignInfos, props, diag);
            // [DEBUG pipe number] 주석 처리하면 이 한 줄이 멈춘다.
            Serilog.Log.Information("[DDW pipe number] cache HookNumber={Count}", diag.PipeNumberAttributes);

            var pipeRows = new List<DdwPipeRow>();
            var pipeIds = new HashSet<Guid>();
            if (pipes != null)
            {
                foreach (var row in pipes)
                {
                    if (row == null)
                        continue;
                    if (row.OperationType >= 2)
                    {
                        diag.DeletedRowsSkipped++;
                        continue;
                    }
                    DdwTypeCodes.ObservePipe(row.PipeType);
                    if (DdwTypeCodes.IsOutsideHookupPipe(row.PipeType))
                    {
                        // 1차 duct/tray 배관 객체는 그래프에 넣지 않는다.
                        diag.SkippedOutsidePipes++;
                        continue;
                    }
                    if (row.PipeType == TakeoffPipeType || row.PipeType == (int)DdwTypeCodes.TakeoffDuct)
                        continue;
                    pipeRows.Add(row);
                    pipeIds.Add(row.InstanceId);
                }
            }

            var endpointsByPipe = new Dictionary<Guid, List<PipeEndpoint>>();
            var pipePocDiameterMm = new Dictionary<Guid, double>();
            if (pipePocs != null)
            {
                foreach (var row in pipePocs)
                {
                    if (row == null)
                        continue;
                    if (row.OperationType >= 2)
                    {
                        diag.DeletedRowsSkipped++;
                        continue;
                    }
                    diag.PipeOwnedPocCount++;
                    List<PipeEndpoint> list;
                    if (!endpointsByPipe.TryGetValue(row.OwnerInstanceId, out list))
                    {
                        list = new List<PipeEndpoint>();
                        endpointsByPipe[row.OwnerInstanceId] = list;
                    }
                    list.Add(ToEndpoint(row, pipeIds, diag));
                    if (row.Diameter.HasValue && row.Diameter.Value > 0)
                        pipePocDiameterMm[row.InstanceId] = row.Diameter.Value;
                    // WebDdw: TB_POCINSTANCES.[tag]/[connectionTag] 열. 속성 map에만 있으면
                    // takeoff Bind가 공백이 되어 Damper[]·연결정보누락이 난다. 열 값을 보강한다.
                    SeedMapIfEmpty(tags, row.InstanceId, row.Tag);
                    SeedMapIfEmpty(connectionTags, row.InstanceId, row.ConnectionTag);
                }
            }

            var pipeDtos = new List<PipeData>(pipeRows.Count);
            for (int i = 0; i < pipeRows.Count; i++)
            {
                var row = pipeRows[i];
                var pipe = new PipeData
                {
                    PipeId = row.InstanceId,
                    Length = NormalizeLength(row.Length),
                    PipeType = row.PipeType,
                    PipeSizeMm = row.PipeSizeMm ?? 0,
                    UtilityName = row.UtilityName ?? "",
                    OpTime = row.OpTime,
                    UserName = FirstFilled(row.UserName, row.LoginId),
                    CompanyName = row.CompanyName ?? ""
                };
                List<PipeEndpoint> eps;
                if (!endpointsByPipe.TryGetValue(row.InstanceId, out eps))
                    eps = new List<PipeEndpoint>();
                pipe.ReplaceEndpoints(eps);
                NoteEndpointShape(pipe, diag);
                pipeDtos.Add(pipe);
            }

            var takeoffs = new List<TakeoffData>();
            if (pipes != null)
            {
                foreach (var row in pipes)
                {
                    if (row == null || row.OperationType >= 2 || row.PipeType != TakeoffPipeType)
                        continue;
                    List<PipeEndpoint> eps;
                    if (!endpointsByPipe.TryGetValue(row.InstanceId, out eps))
                        eps = new List<PipeEndpoint>();
                    var holder = new PipeData { PipeId = row.InstanceId };
                    holder.ReplaceEndpoints(eps);
                    NoteEndpointShape(holder, diag);
                    var takeoff = new TakeoffData
                    {
                        TakeoffId = row.InstanceId,
                        PipeId = ContinuationPipeId(holder.Endpoints, pipeIds),
                        OrdinaryPipeIds = OrdinaryPipeTargets(holder.Endpoints, pipeIds, row.InstanceId)
                    };
                    BindTakeoffPoc(takeoff, holder.Endpoints, pipes, tags, connectionTags);
                    takeoff.Size = TakeoffPocDiameterMm(takeoff, pipePocDiameterMm);
                    takeoffs.Add(takeoff);
                }
            }
            diag.TakeoffCount = takeoffs.Count;
            // [DEBUG pipe number] 주석 처리하면 이 한 줄이 멈춘다.
            int ductIds = 0;
            for (int i = 0; i < takeoffs.Count; i++)
            {
                if (takeoffs[i] != null && takeoffs[i].DuctPipeId != Guid.Empty)
                    ductIds++;
            }
            Serilog.Log.Information("[DDW pipe number] takeoff={Takeoff} ductPipeId={Duct}", takeoffs.Count, ductIds);

            var damperOwnerIds = CollectDamperOwnerIds(models);
            var pocDtos = new List<PocData>();
            if (modelPocs != null)
            {
                foreach (var row in modelPocs)
                {
                    if (row == null)
                        continue;
                    if (row.OperationType >= 2)
                    {
                        diag.DeletedRowsSkipped++;
                        continue;
                    }
                    if (row.OwnerType != ModelOwnerType)
                        continue;
                    diag.ModelPocCount++;
                    var resolved = Resolve(row, pipeIds, diag);
                    string module = LookupModule(modules, row.InstanceId, row.OwnerInstanceId);
                    string utility = FirstNonEmpty(row.InstanceUtilityName, row.TemplateUtilityName);
                    string group = !string.IsNullOrEmpty(row.InstanceUtilityName)
                        ? (row.InstanceUtilityGroupName ?? "")
                        : (row.TemplateUtilityGroupName ?? "");
                    pocDtos.Add(new PocData
                    {
                        InstanceId = row.InstanceId,
                        OwnerId = row.OwnerInstanceId,
                        Outlet = resolved,
                        PointID = Guid.Empty,
                        Tag = FirstFilled(row.Tag, Lookup(tags, row.InstanceId)),
                        ReferenceTag = FirstFilled(row.ConnectionTag, Lookup(connectionTags, row.InstanceId)),
                        PocName = row.PocTemplateName ?? "",
                        Information = DdwGcsEnd.Information(row.Memo),
                        ConnectionOrder = row.ConnectionOrder,
                        Size = damperOwnerIds.Contains(row.OwnerInstanceId)
                            ? DiameterMm(row.Diameter)
                            : ResolveSize(row),
                        UtilityName = utility ?? "",
                        UtilityGroupName = group ?? "",
                        ModuleName = module ?? "",
                        PosX = NormalizeCoord(row.PosX),
                        PosY = NormalizeCoord(row.PosY),
                        PosZ = NormalizeCoord(row.PosZ),
                        BimDesignInfo = Lookup(bimDesignInfos, row.InstanceId)
                    });
                }
            }

            var nodeDtos = new List<NodeInfo>();
            if (models != null)
            {
                foreach (var row in models)
                {
                    if (row == null)
                        continue;
                    if (row.OperationType >= 2)
                    {
                        diag.DeletedRowsSkipped++;
                        continue;
                    }
                    DdwTypeCodes.ObserveModel(row.ModelType);
                    if (string.IsNullOrEmpty(row.ConstructionCode))
                        row.ConstructionCode = Lookup(constructions, row.InstanceId);
                    if (string.IsNullOrEmpty(row.Tag))
                        row.Tag = Lookup(tags, row.InstanceId);
                    if (row.Tag != null)
                        row.Tag = row.Tag.Trim();
                    if (DdwTypeCodes.IsArchitecture(row.ModelType))
                    {
                        diag.SkippedArchitecture++;
                        continue;
                    }
                    if (row.BimYn == 1 && !IsBimTerminal(row) && !IsBenchEquipment(row))
                    {
                        diag.SkippedBimYn1++;
                        continue;
                    }
                    string unresolved;
                    var type = Classify(row, out unresolved);
                    if (type == NodeType.Unknown)
                    {
                        // 콤비 부속(parent_instance_id 있음)은 POC 집계를 위해 Equipment로 남긴다.
                        if (IsModuleChild(row) && !IsNullGuid(row.ParentInstanceId))
                        {
                            type = NodeType.Equipment;
                        }
                        else
                        {
                            diag.UnknownVocabulary++;
                            RememberSample(diag, unresolved);
                            if (IsModuleChild(row))
                                diag.ModuleChildrenSkipped++;
                            continue;
                        }
                    }

                    string bim = row.BimId;
                    if (string.IsNullOrEmpty(bim))
                    {
                        string fromAttr;
                        if (elementIds.TryGetValue(row.InstanceId, out fromAttr))
                            bim = fromAttr;
                    }

                    nodeDtos.Add(new NodeInfo
                    {
                        InstanceId = row.InstanceId,
                        InstanceNumericId = 0,
                        ModelType = row.ModelType ?? 0,
                        DivisionName = row.DivisionName ?? "",
                        Tag = FirstFilled(row.Tag, Lookup(tags, row.InstanceId)),
                        Name = FirstFilled(row.DisplayNm, row.Name),
                        Type = type,
                        Division = row.DivisionType ?? 0,
                        Sub1Name = row.Sub1Name ?? "",
                        Sub2Name = row.Sub2Name ?? "",
                        // Cap·BOM: family_key(fitting)보다 DISPLAY_NM(blind-mf-flange_…)을 둔다.
                        QCode = FirstFilled(row.DisplayNm, row.FamilyKey),
                        ConstructionCode = FirstFilled(row.ConstructionCode, Lookup(constructions, row.InstanceId)),
                        BimId = bim,
                        PosX = NormalizeCoord(row.PosX),
                        PosY = NormalizeCoord(row.PosY),
                        PosZ = NormalizeCoord(row.PosZ),
                        PZ = row.Pz,
                        CompositeYn = row.CompositeYn.HasValue && row.CompositeYn.Value != 0,
                        ParentInstanceId = IsNullGuid(row.ParentInstanceId) ? Guid.Empty : row.ParentInstanceId.Value
                    });
                }
            }

            SpreadHookup(props, pipePocs, pocDtos);
            hookups.AddRange(props.Values);

            return new GraphLoadBundle
            {
                Nodes = nodeDtos,
                Pocs = pocDtos,
                Pipes = pipeDtos,
                Takeoffs = takeoffs,
                HookupNumbers = hookups,
                Diagnostics = diag
            };
        }

        public static double NormalizeLength(double length1)
        {
            if (length1 <= 0)
                return 0;
            return Math.Round(length1, 1, MidpointRounding.AwayFromZero);
        }

        public static long NormalizePz(double posz)
        {
            return (long)Math.Round(posz, 0, MidpointRounding.AwayFromZero);
        }

        public static double NormalizeCoord(double value)
        {
            return Math.Round(value, 1, MidpointRounding.AwayFromZero);
        }

        public static string ParseModuleName(string attributeVal)
        {
            if (string.IsNullOrEmpty(attributeVal))
                return null;
            const string key = "ModuleName=";
            int i = attributeVal.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                return null;
            var rest = attributeVal.Substring(i + key.Length);
            int cut = rest.IndexOfAny(new[] { ';', ',', '\n', '\r' });
            if (cut >= 0)
                rest = rest.Substring(0, cut);
            rest = rest.Trim();
            return rest.Length == 0 ? null : rest;
        }

        /// <summary>
        /// Takeoff 끝점 중 connected poc의 owner가 duct pipe인 것을 고른다. 없으면 연결된 배관 owner를 쓴다.
        /// tag와 connection tag는 그 takeoff POC에서 찾고, 비어 있으면 같은 takeoff의 다른 POC를 본다.
        /// duct pipe 객체는 그래프에 없고, pipe number는 그 id의 속성만 쓴다.
        /// </summary>
        private static void BindTakeoffPoc(
            TakeoffData takeoff,
            IList<PipeEndpoint> endpoints,
            IEnumerable<DdwPipeRow> pipes,
            Dictionary<Guid, string> tags,
            Dictionary<Guid, string> connectionTags)
        {
            var typeById = new Dictionary<Guid, long>();
            if (pipes != null)
            {
                foreach (var row in pipes)
                {
                    if (row != null)
                        typeById[row.InstanceId] = row.PipeType;
                }
            }

            // 설계: Takeoff는 damper(또는 duct) 쪽 connected POC.
            // 일반 훅업 배관(사이즈 변경 접점) 쪽 POC를 PocId로 두면 ByPoc 오탐 TOF가 난다.
            PipeEndpoint chosen = null;
            int chosenRank = -1;
            if (endpoints != null)
            {
                for (int i = 0; i < endpoints.Count; i++)
                {
                    var ep = endpoints[i];
                    if (ep == null || ep.Resolution != PipeEndpointResolution.Connected || !ep.NormalizedTarget.HasValue)
                        continue;
                    if (ep.NormalizedTarget.Value == Guid.Empty)
                        continue;
                    int rank = RankTakeoffPocSide(ep.NormalizedTarget.Value, typeById, takeoff.TakeoffId);
                    if (rank < 0)
                        continue;
                    if (chosen == null || rank > chosenRank)
                    {
                        chosen = ep;
                        chosenRank = rank;
                    }
                }
            }

            if (chosen != null && chosenRank > 0)
            {
                takeoff.PocId = chosen.PocInstanceId;
                if (chosenRank >= 2)
                    takeoff.DuctPipeId = chosen.NormalizedTarget.Value;
            }
            // rank 0(훅업 배관 쪽)만 있으면 PocId를 비운다. ByPoc 오탐 TOF 방지.

            Guid preferredPoc = takeoff.PocId;
            if (preferredPoc == Guid.Empty && endpoints != null)
            {
                for (int i = 0; i < endpoints.Count; i++)
                {
                    var ep = endpoints[i];
                    if (ep != null && ep.PocInstanceId != Guid.Empty)
                    {
                        preferredPoc = ep.PocInstanceId;
                        break;
                    }
                }
            }
            Guid tagPoc = PocWithValue(endpoints, tags, preferredPoc);
            Guid connectionPoc = PocWithValue(endpoints, connectionTags, preferredPoc);
            takeoff.Tag = FirstFilled(
                Lookup(tags, tagPoc),
                FirstFilled(Lookup(tags, takeoff.TakeoffId), Lookup(tags, preferredPoc)));
            takeoff.ConnectionTag = FirstFilled(
                Lookup(connectionTags, connectionPoc),
                FirstFilled(Lookup(connectionTags, takeoff.TakeoffId), Lookup(connectionTags, preferredPoc)));
        }

        private static void SeedMapIfEmpty(Dictionary<Guid, string> map, Guid id, string value)
        {
            if (map == null || id == Guid.Empty || string.IsNullOrWhiteSpace(value))
                return;
            string existing;
            if (map.TryGetValue(id, out existing) && !string.IsNullOrWhiteSpace(existing))
                return;
            map[id] = value.Trim();
        }

        private static Guid PocWithValue(IList<PipeEndpoint> endpoints, Dictionary<Guid, string> values, Guid preferred)
        {
            if (!string.IsNullOrEmpty(Lookup(values, preferred)))
                return preferred;
            if (endpoints == null)
                return preferred;
            for (int i = 0; i < endpoints.Count; i++)
            {
                var ep = endpoints[i];
                if (ep == null || ep.PocInstanceId == Guid.Empty)
                    continue;
                if (!string.IsNullOrEmpty(Lookup(values, ep.PocInstanceId)))
                    return ep.PocInstanceId;
            }
            return preferred;
        }

        public static Guid ContinuationPipeId(IList<PipeEndpoint> endpoints, ISet<Guid> ordinaryPipeIds)
        {
            Guid[] all = OrdinaryPipeTargets(endpoints, ordinaryPipeIds, Guid.Empty);
            return all != null && all.Length > 0 ? all[0] : Guid.Empty;
        }

        /// <summary>Takeoff 끝점이 가리키는 일반(훅업) 배관 id 목록. takeoff 자신은 제외.</summary>
        public static Guid[] OrdinaryPipeTargets(IList<PipeEndpoint> endpoints, ISet<Guid> ordinaryPipeIds, Guid takeoffId)
        {
            if (endpoints == null || ordinaryPipeIds == null)
                return Array.Empty<Guid>();
            var list = new List<Guid>();
            for (int i = 0; i < endpoints.Count; i++)
            {
                var ep = endpoints[i];
                if (ep == null || ep.Resolution != PipeEndpointResolution.Connected || !ep.NormalizedTarget.HasValue)
                    continue;
                Guid target = ep.NormalizedTarget.Value;
                if (target == Guid.Empty || target == takeoffId)
                    continue;
                if (!ordinaryPipeIds.Contains(target))
                    continue;
                if (!list.Contains(target))
                    list.Add(target);
            }
            return list.ToArray();
        }

        /// <summary>
        /// 3=duct, 2=damper/model류, 1=기타, 0=일반 훅업 배관(PocId 후보에서 제외).
        /// </summary>
        private static int RankTakeoffPocSide(Guid targetId, Dictionary<Guid, long> typeById, Guid takeoffId)
        {
            if (targetId == Guid.Empty || targetId == takeoffId)
                return -1;
            long type;
            if (typeById != null && typeById.TryGetValue(targetId, out type))
            {
                if (type == DdwTypeCodes.TakeoffPipe || type == TakeoffPipeType)
                    return -1;
                string family = DdwTypeCodes.PipeFamily(type);
                if (family == "duct")
                    return 3;
                // standard/bending 등 훅업 배관 — 사이즈 변경 접점 쪽. PocId로 쓰지 않는다.
                if (family == "pipe")
                    return 0;
                return 1;
            }
            // type map에 없음 → damper 등 model 쪽으로 본다.
            return 2;
        }

        private static void AbsorbAttributes(
            IEnumerable<DdwAttributeRow> attributes,
            Dictionary<Guid, string> elementIds,
            Dictionary<Guid, string> modules,
            Dictionary<Guid, string> tags,
            Dictionary<Guid, string> constructions,
            Dictionary<Guid, string> connectionTags,
            Dictionary<Guid, string> bimDesignInfos,
            Dictionary<Guid, DynamicPropertiesData> props,
            DdwLoadDiagnostics diag)
        {
            if (attributes == null)
                return;
            foreach (var row in attributes)
            {
                if (row == null)
                    continue;
                if (row.OperationType >= 2)
                {
                    diag.DeletedRowsSkipped++;
                    continue;
                }
                if (string.Equals(row.Name, ElementIdNumberAttribute, StringComparison.OrdinalIgnoreCase))
                    Put(elementIds, row, diag);
                else if (string.Equals(row.Name, ModuleInfoAttribute, StringComparison.OrdinalIgnoreCase))
                {
                    var module = ParseModuleName(row.Value);
                    if (module == null)
                        continue;
                    if (modules.ContainsKey(row.OwnerId))
                        diag.AttributeDuplicates++;
                    else
                        modules[row.OwnerId] = module;
                }
                else if (string.Equals(row.Name, "tag", StringComparison.OrdinalIgnoreCase))
                    Put(tags, row, diag);
                else if (string.Equals(row.Name, "Construction-code", StringComparison.OrdinalIgnoreCase))
                    Put(constructions, row, diag);
                else if (string.Equals(row.Name, "ConnectionTag", StringComparison.OrdinalIgnoreCase))
                    Put(connectionTags, row, diag);
                else if (string.Equals(row.Name, "BIM_DESIGN_INFO", StringComparison.OrdinalIgnoreCase))
                    Put(bimDesignInfos, row, diag);
                else if (IsHookNumberAttribute(row.Name) && !string.IsNullOrEmpty(row.Value))
                {
                    var dp = Prop(props, row.OwnerId);
                    bool primary = string.Equals(row.Name, "HookNumber", StringComparison.OrdinalIgnoreCase);
                    if (primary || string.IsNullOrWhiteSpace(dp.HookupNumber))
                    {
                        dp.HookupNumber = row.Value;
                        dp.PipeNumber = row.Value;
                        diag.PipeNumberAttributes++;
                    }
                }
            }
        }

        /// <summary>DDW 2차 훅업 번호. HookNumber가 본이름이고 HookupNumber는 예전 별칭이다.</summary>
        private static bool IsHookNumberAttribute(string name)
        {
            return string.Equals(name, "HookNumber", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "HookupNumber", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// HookNumber가 배관·모델 id에 있으면 그 id를 쓰고, POC id에만 있으면 배관 id와 모델 id로 올린다.
        /// 추적 스텝과 GetHookupNumber는 배관 id·노드 id를 본다.
        /// </summary>
        private static void SpreadHookup(
            Dictionary<Guid, DynamicPropertiesData> props,
            IEnumerable<DdwPocRow> pipePocs,
            List<PocData> modelPocs)
        {
            if (props == null)
                return;
            if (pipePocs != null)
            {
                foreach (var row in pipePocs)
                {
                    if (row == null || row.InstanceId == Guid.Empty || row.OwnerInstanceId == Guid.Empty)
                        continue;
                    CopyHookupIfEmpty(props, row.OwnerInstanceId, row.InstanceId);
                    CopyHookupIfEmpty(props, row.InstanceId, row.OwnerInstanceId);
                }
            }
            if (modelPocs != null)
            {
                for (int i = 0; i < modelPocs.Count; i++)
                {
                    var poc = modelPocs[i];
                    if (poc == null || poc.InstanceId == Guid.Empty || poc.OwnerId == Guid.Empty)
                        continue;
                    CopyHookupIfEmpty(props, poc.OwnerId, poc.InstanceId);
                    CopyHookupIfEmpty(props, poc.InstanceId, poc.OwnerId);
                }
            }
        }

        private static void CopyHookupIfEmpty(Dictionary<Guid, DynamicPropertiesData> props, Guid targetId, Guid sourceId)
        {
            if (targetId == Guid.Empty || sourceId == Guid.Empty || targetId == sourceId)
                return;
            DynamicPropertiesData source;
            if (!props.TryGetValue(sourceId, out source) || source == null || string.IsNullOrWhiteSpace(source.HookupNumber))
                return;
            var target = Prop(props, targetId);
            if (!string.IsNullOrWhiteSpace(target.HookupNumber))
                return;
            target.HookupNumber = source.HookupNumber;
            target.PipeNumber = source.HookupNumber;
        }

        private static DynamicPropertiesData Prop(Dictionary<Guid, DynamicPropertiesData> props, Guid ownerId)
        {
            DynamicPropertiesData dp;
            if (!props.TryGetValue(ownerId, out dp))
            {
                dp = new DynamicPropertiesData { PointID = ownerId };
                props[ownerId] = dp;
            }
            return dp;
        }

        private static void Put(Dictionary<Guid, string> map, DdwAttributeRow row, DdwLoadDiagnostics diag)
        {
            if (string.IsNullOrEmpty(row.Value))
                return;
            if (map.ContainsKey(row.OwnerId))
                diag.AttributeDuplicates++;
            else
                map[row.OwnerId] = row.Value;
        }

        private static string Lookup(Dictionary<Guid, string> map, Guid id)
        {
            string value;
            if (map != null && map.TryGetValue(id, out value))
                return value;
            return null;
        }

        private static string FirstFilled(string first, string second)
        {
            if (!string.IsNullOrEmpty(first))
                return first;
            return second ?? "";
        }

        private static string LookupModule(Dictionary<Guid, string> modules, Guid pocId, Guid ownerId)
        {
            string value;
            if (modules.TryGetValue(pocId, out value))
                return value;
            if (modules.TryGetValue(ownerId, out value))
                return value;
            return null;
        }

        private static PipeEndpoint ToEndpoint(DdwPocRow row, ISet<Guid> pipeIds, DdwLoadDiagnostics diag)
        {
            Guid? target;
            var resolution = ResolveRaw(row, pipeIds, out target, diag);
            return new PipeEndpoint
            {
                PocInstanceId = row.InstanceId,
                ConnectionOrder = row.ConnectionOrder,
                NormalizedTarget = target,
                Resolution = resolution
            };
        }

        private static Guid? Resolve(DdwPocRow row, ISet<Guid> pipeIds, DdwLoadDiagnostics diag)
        {
            Guid? target;
            var resolution = ResolveRaw(row, pipeIds, out target, diag);
            if (resolution == PipeEndpointResolution.Connected)
                return target;
            return null;
        }

        private static PipeEndpointResolution ResolveRaw(DdwPocRow row, ISet<Guid> pipeIds, out Guid? target, DdwLoadDiagnostics diag)
        {
            target = null;
            if (!row.ConnectedPocId.HasValue || row.ConnectedPocId.Value == Guid.Empty)
            {
                diag.UnconnectedCount++;
                return PipeEndpointResolution.Unconnected;
            }
            if (!row.TargetInstanceId.HasValue || row.TargetInstanceId.Value == Guid.Empty)
            {
                diag.DanglingCount++;
                return PipeEndpointResolution.Dangling;
            }
            if (row.TargetOwnerType == ModelOwnerType)
            {
                target = row.TargetInstanceId;
                diag.ConnectedCount++;
                return PipeEndpointResolution.Connected;
            }
            if (row.TargetOwnerType == PipeOwnerType
                && row.TargetOwnerInstanceId.HasValue
                && row.TargetOwnerInstanceId.Value != Guid.Empty)
            {
                target = row.TargetOwnerInstanceId;
                diag.ConnectedCount++;
                return PipeEndpointResolution.Connected;
            }
            if (row.TargetOwnerInstanceId.HasValue
                && row.TargetOwnerInstanceId.Value != Guid.Empty
                && pipeIds != null
                && pipeIds.Contains(row.TargetOwnerInstanceId.Value))
            {
                target = row.TargetOwnerInstanceId;
                diag.ConnectedCount++;
                return PipeEndpointResolution.Connected;
            }
            diag.DanglingCount++;
            return PipeEndpointResolution.Dangling;
        }

        private static void NoteEndpointShape(PipeData pipe, DdwLoadDiagnostics diag)
        {
            int n = pipe.Endpoints == null ? 0 : pipe.Endpoints.Count;
            if (n > diag.MaxEndpoints)
                diag.MaxEndpoints = n;
            if (n >= 4)
                diag.PipesWithFourOrMore++;
            var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int order = pipe.Endpoints[i].ConnectionOrder;
                if (!seen.Add(order))
                    diag.DuplicateConnectionOrders++;
            }
        }

        private static double ResolveSize(DdwPocRow row)
        {
            bool square = row.PocShape == SquarePocShape;
            double? instance = square ? row.Width : row.Diameter;
            if (instance.HasValue && instance.Value != 0)
                return instance.Value;
            double? template = square ? row.TemplateWidth : row.TemplateDiameter;
            if (template.HasValue)
                return template.Value;
            return 0;
        }

        /// <summary>DDW Damper·Takeoff POC 구경. TB_POCINSTANCES.DIAMETER(mm)만 쓴다.</summary>
        private static double DiameterMm(double? diameter)
        {
            if (diameter.HasValue && diameter.Value > 0)
                return diameter.Value;
            return 0;
        }

        private static HashSet<Guid> CollectDamperOwnerIds(IEnumerable<DdwModelRow> models)
        {
            var ids = new HashSet<Guid>();
            if (models == null)
                return ids;
            foreach (var row in models)
            {
                if (row == null || row.InstanceId == Guid.Empty)
                    continue;
                string unresolved;
                if (Classify(row, out unresolved) == NodeType.Damper)
                    ids.Add(row.InstanceId);
            }
            return ids;
        }

        private static double TakeoffPocDiameterMm(
            TakeoffData takeoff,
            Dictionary<Guid, double> pipePocDiameterMm)
        {
            if (takeoff == null || pipePocDiameterMm == null || takeoff.PocId == Guid.Empty)
                return 0;
            double diameter;
            if (pipePocDiameterMm.TryGetValue(takeoff.PocId, out diameter) && diameter > 0)
                return diameter;
            return 0;
        }

        private static string FirstNonEmpty(string first, string second)
        {
            if (!string.IsNullOrEmpty(first))
                return first;
            return second ?? "";
        }

        public static NodeType Classify(DdwModelRow row, out string unresolved)
        {
            unresolved = null;
            if (row == null)
            {
                unresolved = "null";
                return NodeType.Unknown;
            }
            string sub1 = row.Sub1Name ?? "";
            string sub2 = row.Sub2Name ?? "";
            if (!string.IsNullOrEmpty(row.ConstructionCode)
                && row.ConstructionCode.IndexOf("Delete", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                unresolved = "delete";
                return NodeType.Unknown;
            }
            if (NameIs(sub1, "Damper") || row.ModelType == (int)DdwTypeCodes.Damper)
                return NodeType.Damper;
            if (IsNozzle(sub1, sub2, row.Sub1DivisionType)
                || row.ModelType == (int)DdwTypeCodes.Nozzle
                || Contains(row.Name, "노즐")
                || Contains(row.Name, "nozzle"))
                return NodeType.Nozzle;
            if (IsFacility(sub1))
                return NodeType.Equipment;
            if (IsEquipment(row))
                return NodeType.Equipment;
            // model_type 50594049 등 설비 코드는 Fitting(sub1=environment 등)보다 먼저 본다.
            if (IsFamilyEquipment(row) || IsModelTypeEquipment(row))
                return NodeType.Equipment;
            if (IsFitting(row))
                return NodeType.Fitting;
            if (DdwTypeCodes.IsHookupComponent(row.ModelType))
                return NodeType.Fitting;
            unresolved = sub1 + "|" + sub2 + "|" + (row.ModelType.HasValue ? row.ModelType.Value.ToString() : "");
            return NodeType.Unknown;
        }

        private static bool IsBimTerminal(DdwModelRow row)
        {
            if (row.ModelType == (int)DdwTypeCodes.Nozzle || row.ModelType == (int)DdwTypeCodes.Damper)
                return true;
            if (NameIs(row.Sub1Name, "Damper"))
                return true;
            return Contains(row.Name, "노즐") || Contains(row.Name, "nozzle");
        }

        private static bool IsFacility(string sub1)
        {
            return (sub1 ?? "").StartsWith("7-", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFamilyEquipment(DdwModelRow row)
        {
            return string.Equals((row.FamilyKey ?? "").Trim(), "equipment", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsBenchEquipment(DdwModelRow row)
        {
            if (DdwTypeCodes.IsArchitecture(row.ModelType))
                return false;
            if (IsFamilyEquipment(row) || IsFacility(row.Sub1Name))
                return true;
            return IsEquipmentModelType(row);
        }

        private static bool IsModelTypeEquipment(DdwModelRow row)
        {
            if (row.BimYn == 1 || DdwTypeCodes.IsArchitecture(row.ModelType))
                return false;
            return IsEquipmentModelType(row);
        }

        private static bool IsEquipmentModelType(DdwModelRow row)
        {
            if (row.ModelType != (int)DdwTypeCodes.Equipment
                && row.ModelType != (int)DdwTypeCodes.Equipments
                && row.ModelType != (int)DdwTypeCodes.EtcEquipment)
                return false;
            string sub = row.Sub1Name ?? "";
            if (NameIs(sub, "GRATING") || NameIs(sub, "BIM"))
                return false;
            if (Contains(sub, "structure") || Contains(sub, "wall") || Contains(sub, "floor")
                || Contains(sub, "column") || Contains(sub, "beam"))
                return false;
            return true;
        }

        private static bool IsNozzle(string sub1, string sub2, int? sub1Division)
        {
            if (!NameIs(sub1, "TAKE-OFF"))
                return false;
            if (sub1Division.HasValue && sub1Division.Value == 0)
                return false;
            if (!sub1Division.HasValue)
                return false;
            if (NameIs(sub1, "Damper"))
                return false;
            return Contains(sub2, "Nozzle") || Contains(sub2, "valvebox");
        }

        private static bool IsEquipment(DdwModelRow row)
        {
            if ((row.DivisionType ?? -1) != 0)
                return false;
            if (string.IsNullOrEmpty(row.Sub1Name))
                return false;
            if (IsExcludedEquipmentSub(row.Sub1Name))
                return false;
            if (!string.IsNullOrEmpty(row.ConstructionCode)
                && row.ConstructionCode.IndexOf("Delete", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            if (row.Pz >= 100000)
                return false;
            if (!row.CompositeYn.HasValue || row.CompositeYn.Value == 0)
                return false;
            if (!IsNullGuid(row.ParentInstanceId))
                return false;
            return true;
        }

        private static bool IsFitting(DdwModelRow row)
        {
            int division = row.DivisionType ?? -1;
            if (division != 0 && division != 3)
                return false;
            if (string.IsNullOrEmpty(row.Sub1Name))
                return false;
            if (IsExcludedFittingSub(row.Sub1Name))
                return false;
            if (Contains(row.Name, "Nozzle"))
                return false;
            return true;
        }

        private static bool IsExcludedEquipmentSub(string sub1)
        {
            return NameIs(sub1, "BIM")
                || NameIs(sub1, "3-template")
                || NameIs(sub1, "5-electrical");
        }

        private static bool IsExcludedFittingSub(string sub1)
        {
            return NameIs(sub1, "Damper")
                || NameIs(sub1, "1-MAIN TOOL")
                || NameIs(sub1, "2-SUB TOOL")
                || NameIs(sub1, "3-TEMPLATE")
                || NameIs(sub1, "4-PCS")
                || NameIs(sub1, "5-ELECTRICAL")
                || NameIs(sub1, "6-GCS-S.GAS")
                || NameIs(sub1, "6-GCS-CHEMICAL");
        }

        private static bool IsModuleChild(DdwModelRow row)
        {
            if (!row.CompositeYn.HasValue || row.CompositeYn.Value == 0)
                return true;
            return !IsNullGuid(row.ParentInstanceId);
        }

        private static bool IsNullGuid(Guid? value)
        {
            return !value.HasValue || value.Value == Guid.Empty;
        }

        private static bool NameIs(string value, string expected)
        {
            return string.Equals(value ?? "", expected, StringComparison.OrdinalIgnoreCase);
        }

        private static bool Contains(string value, string part)
        {
            return !string.IsNullOrEmpty(value)
                && value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void RememberSample(DdwLoadDiagnostics diag, string sample)
        {
            if (string.IsNullOrEmpty(sample) || diag.UnknownSamples.Count >= 32)
                return;
            if (!diag.UnknownSamples.Contains(sample))
                diag.UnknownSamples.Add(sample);
        }
    }
}
