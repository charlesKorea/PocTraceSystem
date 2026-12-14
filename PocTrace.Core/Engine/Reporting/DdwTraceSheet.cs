using System;
using System.Collections.Generic;
using System.Text;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Data;
using PocTrace.Core.Models;
using Serilog;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// 추적 Pipe 시트. 한 행은 경로의 한 홉이다. Num은 1부터다.
    /// x2_m은 DDW id와 타입 이름을 쓴다. x1, x2는 숫자 id와 노드 종류를 쓰고, Takeoff hookup은 그 배관 id를 본다.
    /// </summary>
    public static class DdwTraceSheet
    {
        // [DEBUG pipe number] false로 바꾸거나 아래 LogPipeNumberLookup 호출을 주석 처리하면 로그가 멈춘다.
        private const bool LogPipeNumberLookupEnabled = true;

        public static readonly string[] Headers =
        {
            "Very First Start Poc InstanceId",
            "S: Instance Id", "S: Model Name", "S: Poc Name", "S: Poc Instance Id",
            "Num", "Pipe UT Group", "P: UT", "P: Size", "P: Length", "P: Hookup Number",
            "T: Poc", "T: Model Name", "T: Type", "T: Division", "T: Subdivision1", "T: Subdivision2",
            "T: Tag", "T: Connection Tag"
        };

        public static List<object[]> Build(IGraphCache cache, IList<TraceResult> results)
        {
            var rows = new List<object[]>();
            if (cache == null || results == null)
                return rows;
            bool ddw = DdwLine.IsCacheKey(cache.DbName);
            int s5dPipeRows = 0;
            int s5dHookupRows = 0;

            for (int r = 0; r < results.Count; r++)
            {
                var result = results[r];
                if (result == null || result.Steps == null)
                    continue;
                for (int i = 1; i < result.Steps.Count; i++)
                {
                    var prev = result.Steps[i - 1];
                    var cur = result.Steps[i];
                    if (cur == null)
                        continue;
                    Guid startPocId = ResolveStartPoc(cache, result, prev, cur, i);
                    Guid endPocId = ResolveEndPoc(cache, prev, cur, startPocId);
                    bool endPipe = IsPipe(cur);
                    string tag;
                    string connectionTag;
                    Guid attributeOwner;
                    ResolveAttributes(cache, cur, endPocId, out tag, out connectionTag, out attributeOwner);
                    // [DEBUG pipe number] x2_m만. x1, x2 엑셀에 DDW SQL을 붙이지 않는다.
                    if (ddw && LogPipeNumberLookupEnabled)
                        LogPipeNumberLookup(cache, result, i, cur, endPocId, attributeOwner, Prop(cache, attributeOwner, true));
                    Guid ownerId;
                    string ownerName;
                    if (endPipe)
                    {
                        // 날배관: POC owner를 따라가면 Fitting/Unknown처럼 보인다. Pipe 자체 + "pipe".
                        ownerId = cur.NodeId;
                        ownerName = "pipe";
                    }
                    else
                    {
                        StartOwner(cache, startPocId, prev, out ownerId, out ownerName);
                        if (string.Equals(ownerName, "Unknown", StringComparison.OrdinalIgnoreCase))
                            ownerName = "";
                    }
                    string hookupNumber = HookupText(cache, cur, attributeOwner, startPocId, endPocId, endPipe);
                    if (!ddw && endPipe)
                    {
                        s5dPipeRows++;
                        if (!string.IsNullOrWhiteSpace(hookupNumber))
                            s5dHookupRows++;
                    }
                    rows.Add(new object[]
                    {
                        IdText(cache, result.StartPocId, ddw),
                        StartIdText(cache, ownerId, ddw, endPipe),
                        ownerName,
                        PocName(cache, startPocId, prev),
                        IdText(cache, startPocId, ddw),
                        i,
                        UtilityGroup(cache, endPocId),
                        Utility(cache, endPocId, cur, endPipe),
                        PipeSize(cache, cur, endPipe),
                        endPipe ? PipeLength(cache, cur.NodeId) : 0d,
                        hookupNumber,
                        PocName(cache, endPocId, cur),
                        EndModelName(cache, cur, endPipe),
                        EndType(cache, cur, endPipe, ddw),
                        DivisionText(cache, cur, endPipe),
                        endPipe ? "" : (cache.GetSubdivision1(cur.NodeId) ?? ""),
                        endPipe ? "" : (cache.GetSubdivision2(cur.NodeId) ?? ""),
                        tag,
                        connectionTag
                    });
                }
            }
            if (!ddw)
                Log.Information(
                    "[S5D Pipe sheet hookup] line={Line} pipeRows={PipeRows} hookupFilled={Filled} blank={Blank}",
                    cache.DbName ?? "",
                    s5dPipeRows,
                    s5dHookupRows,
                    s5dPipeRows - s5dHookupRows);
            return rows;
        }

        /// <summary>그 행 시작 POC의 owner. 추적 첫 설비가 아니라 행마다 바뀐다.</summary>
        private static void StartOwner(IGraphCache cache, Guid startPocId, TraceStep prev, out Guid ownerId, out string modelName)
        {
            ownerId = Guid.Empty;
            modelName = "";
            PocData poc;
            if (startPocId != Guid.Empty && cache.TryGetPoc(startPocId, out poc) && poc != null && poc.OwnerId != Guid.Empty)
                ownerId = poc.OwnerId;
            else if (prev != null)
                ownerId = prev.NodeId;
            if (ownerId == Guid.Empty)
                return;
            modelName = cache.GetNodeName(ownerId) ?? "";
            if (string.Equals(modelName, "Unknown", StringComparison.OrdinalIgnoreCase))
                modelName = "";
            if (!string.IsNullOrEmpty(modelName))
                return;
            PipeData pipe;
            if (cache.TryGetPipe(ownerId, out pipe))
                modelName = "pipe";
        }

        private static Guid ResolveStartPoc(IGraphCache cache, TraceResult result, TraceStep prev, TraceStep cur, int index)
        {
            if (index == 1)
                return result.StartPocId;
            if (prev == null)
                return Guid.Empty;
            if (IsPipe(prev))
            {
                var ep = EndpointLeaving(cache, prev.NodeId, prev.OutletUsed, cur.NodeId);
                return EndpointPoc(cache, ep);
            }
            PocData poc = PocOnOwner(cache, prev.NodeId, prev.OutletUsed, cur.NodeId);
            return poc == null ? Guid.Empty : poc.InstanceId;
        }

        private static Guid ResolveEndPoc(IGraphCache cache, TraceStep prev, TraceStep cur, Guid startPocId)
        {
            if (IsPipe(cur))
            {
                Guid from = startPocId != Guid.Empty ? startPocId : (prev == null ? Guid.Empty : prev.NodeId);
                var ep = EndpointArriving(cache, cur.NodeId, from, prev == null ? Guid.Empty : prev.NodeId);
                return EndpointPoc(cache, ep);
            }
            if (prev != null && prev.OutletUsed.HasValue && cache.TryGetPoc(prev.OutletUsed.Value, out _))
                return prev.OutletUsed.Value;
            PocData poc = PocOnOwner(cache, cur.NodeId, prev == null ? (Guid?)null : prev.OutletUsed, Guid.Empty);
            return poc == null ? Guid.Empty : poc.InstanceId;
        }

        private static PipeEndpoint EndpointLeaving(IGraphCache cache, Guid pipeId, Guid? outlet, Guid nextId)
        {
            PipeData pipe;
            if (!cache.TryGetPipe(pipeId, out pipe) || pipe.Endpoints == null)
                return null;
            for (int i = 0; i < pipe.Endpoints.Count; i++)
            {
                var ep = pipe.Endpoints[i];
                if (ep == null || !ep.NormalizedTarget.HasValue)
                    continue;
                if ((outlet.HasValue && ep.NormalizedTarget.Value == outlet.Value) || ep.NormalizedTarget.Value == nextId)
                    return ep;
            }
            return null;
        }

        private static PipeEndpoint EndpointArriving(IGraphCache cache, Guid pipeId, Guid fromPoc, Guid fromNode)
        {
            PipeData pipe;
            if (!cache.TryGetPipe(pipeId, out pipe) || pipe.Endpoints == null)
                return null;
            for (int i = 0; i < pipe.Endpoints.Count; i++)
            {
                var ep = pipe.Endpoints[i];
                if (ep == null || !ep.NormalizedTarget.HasValue)
                    continue;
                if (ep.NormalizedTarget.Value == fromPoc || ep.NormalizedTarget.Value == fromNode)
                    return ep;
            }
            return null;
        }

        private static PocData PocOnOwner(IGraphCache cache, Guid ownerId, Guid? outlet, Guid nextId)
        {
            var list = cache.GetPocsByOwner(ownerId);
            if (list == null)
                return null;
            PocData first = null;
            foreach (var poc in list)
            {
                if (poc == null)
                    continue;
                if (first == null)
                    first = poc;
                if (outlet.HasValue && (poc.InstanceId == outlet.Value || (poc.Outlet.HasValue && poc.Outlet.Value == outlet.Value)))
                    return poc;
                if (poc.Outlet.HasValue && poc.Outlet.Value == nextId)
                    return poc;
            }
            return first;
        }

        private static bool IsPipe(TraceStep step)
        {
            return step != null && step.NodeType != null && step.NodeType.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>DDW는 끝점의 POC id다. S5D outlet은 대상 id만 있고, 그 대상이 POC일 때 그 id를 쓴다.</summary>
        private static Guid EndpointPoc(IGraphCache cache, PipeEndpoint ep)
        {
            if (ep == null)
                return Guid.Empty;
            if (ep.PocInstanceId != Guid.Empty)
                return ep.PocInstanceId;
            if (ep.NormalizedTarget.HasValue && cache.TryGetPoc(ep.NormalizedTarget.Value, out _))
                return ep.NormalizedTarget.Value;
            return Guid.Empty;
        }

        private static string IdText(IGraphCache cache, Guid id, bool ddw)
        {
            if (id == Guid.Empty)
                return "";
            if (ddw)
                return DdwId.Text(id);
            NodeInfo node;
            if (cache.TryGetNode(id, out node) && node != null && node.InstanceNumericId != 0)
                return TraceResultExcelExporter.FormatInstanceIdText(node.InstanceNumericId);
            return id.ToString("D").ToUpperInvariant();
        }

        private static string StartIdText(IGraphCache cache, Guid id, bool ddw, bool pipe)
        {
            if (!ddw && pipe && id != Guid.Empty)
                return id.ToString("D").ToUpperInvariant();
            return IdText(cache, id, ddw);
        }

        private static string PocName(IGraphCache cache, Guid pocId, TraceStep fallback)
        {
            string label = PocLabel(cache, pocId);
            if (pocId != Guid.Empty || fallback == null || fallback.NodeType == null)
                return label;
            if (fallback.NodeType.Equals("Takeoff", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrEmpty(fallback.NodeName) ? "Takeoff" : fallback.NodeName;
            return label;
        }

        private static string PocLabel(IGraphCache cache, Guid pocId)
        {
            PocData poc;
            if (pocId != Guid.Empty && cache.TryGetPoc(pocId, out poc) && poc != null && !string.IsNullOrEmpty(poc.PocName))
                return poc.PocName;
            return "pipe";
        }

        private static string EndType(IGraphCache cache, TraceStep step, bool endPipe, bool ddw)
        {
            if (!ddw)
                return step.NodeType ?? "";
            if (endPipe)
            {
                PipeData pipe;
                if (!cache.TryGetPipe(step.NodeId, out pipe) || pipe.PipeType == 0)
                    return "";
                return DdwTypeCodes.PipeMeaning(pipe.PipeType) ?? "";
            }
            if (step.NodeType != null && step.NodeType.Equals("Takeoff", StringComparison.OrdinalIgnoreCase))
                return "takeoff";
            NodeInfo node;
            if (!cache.TryGetNode(step.NodeId, out node) || node.ModelType == 0)
                return "";
            return DdwTypeCodes.ModelMeaning(node.ModelType) ?? "";
        }

        private static string EndModelName(IGraphCache cache, TraceStep step, bool endPipe)
        {
            if (endPipe)
                return "pipe";
            if (!string.IsNullOrEmpty(step.NodeName))
                return step.NodeName;
            return cache.GetNodeName(step.NodeId) ?? "";
        }

        private static string DivisionText(IGraphCache cache, TraceStep step, bool endPipe)
        {
            if (endPipe)
                return "";
            NodeInfo node;
            if (cache.TryGetNode(step.NodeId, out node) && !string.IsNullOrEmpty(node.DivisionName))
                return node.DivisionName;
            return cache.GetDivision(step.NodeId) ?? "";
        }

        private static string UtilityGroup(IGraphCache cache, Guid pocId)
        {
            PocData poc;
            if (pocId != Guid.Empty && cache.TryGetPoc(pocId, out poc) && poc != null)
                return poc.UtilityGroupName ?? "";
            return "";
        }

        private static string Utility(IGraphCache cache, Guid pocId, TraceStep step, bool endPipe)
        {
            PocData poc;
            if (pocId != Guid.Empty && cache.TryGetPoc(pocId, out poc) && poc != null && !string.IsNullOrEmpty(poc.UtilityName))
                return poc.UtilityName;
            if (endPipe)
            {
                PipeData pipe;
                if (cache.TryGetPipe(step.NodeId, out pipe))
                    return pipe.UtilityName ?? "";
            }
            return "";
        }

        private static object PipeSize(IGraphCache cache, TraceStep step, bool endPipe)
        {
            if (!endPipe)
                return "";
            PipeData pipe;
            if (!cache.TryGetPipe(step.NodeId, out pipe) || pipe.PipeSizeMm <= 0)
                return "";
            return pipe.PipeSizeMm;
        }

        private static double PipeLength(IGraphCache cache, Guid pipeId)
        {
            PipeData pipe;
            if (!cache.TryGetPipe(pipeId, out pipe))
                return 0;
            return pipe.Length;
        }

        /// <summary>
        /// tag와 connection tag는 POC id. pipe number와 hookup number는 객체 id.
        /// 노즐 객체 id가 스텝에 있고, 스텝 id가 POC면 owner로 올린다.
        /// Takeoff는 그 POC의 connected poc를 한 번만 따라간 duct pipe id를 쓴다.
        /// </summary>
        private static void ResolveAttributes(IGraphCache cache, TraceStep step, Guid endPocId, out string tag, out string connectionTag, out Guid attributeOwner)
        {
            tag = "";
            connectionTag = "";
            attributeOwner = Guid.Empty;
            if (step == null)
                return;

            if (step.NodeType != null && step.NodeType.Equals("Takeoff", StringComparison.OrdinalIgnoreCase))
            {
                TakeoffData takeoff;
                if (cache.TryGetTakeoff(step.NodeId, out takeoff) && takeoff != null)
                {
                    tag = takeoff.Tag ?? "";
                    connectionTag = takeoff.ConnectionTag ?? "";
                    if (DdwLine.IsCacheKey(cache.DbName))
                        attributeOwner = takeoff.DuctPipeId;
                    else if (takeoff.PipeId != Guid.Empty)
                        attributeOwner = takeoff.PipeId;
                    else
                        attributeOwner = takeoff.TakeoffId;
                }
                return;
            }

            tag = PocTag(cache, endPocId);
            connectionTag = ConnectionTag(cache, endPocId);
            attributeOwner = step.NodeId;
            PocData poc;
            if (cache.TryGetPoc(step.NodeId, out poc) && poc != null && poc.OwnerId != Guid.Empty)
                attributeOwner = poc.OwnerId;
        }

        private static string PocTag(IGraphCache cache, Guid pocId)
        {
            PocData poc;
            if (pocId != Guid.Empty && cache.TryGetPoc(pocId, out poc) && poc != null)
                return poc.Tag ?? "";
            return "";
        }

        private static string ConnectionTag(IGraphCache cache, Guid pocId)
        {
            PocData poc;
            if (pocId != Guid.Empty && cache.TryGetPoc(pocId, out poc) && poc != null)
                return poc.ReferenceTag ?? "";
            return "";
        }

        /// <summary>
        /// 속성 주인의 dynamic property가 먼저다. 비어 있으면 추적이 스텝에 담은 hookup(검수 로직과 같은 값)을 쓰고,
        /// 배관이면 배관 id와 양 끝 POC id의 dynamic property를 차례로 본다.
        /// </summary>
        private static string HookupText(
            IGraphCache cache,
            TraceStep step,
            Guid attributeOwner,
            Guid startPocId,
            Guid endPocId,
            bool endPipe)
        {
            string value = Prop(cache, attributeOwner, false);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            if (step == null)
                return "";
            if (!string.IsNullOrWhiteSpace(step.HookupNumber))
                return step.HookupNumber;
            if (!endPipe)
                return "";
            value = Prop(cache, step.NodeId, false);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            value = PocHookup(cache, startPocId);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            value = PocHookup(cache, endPocId);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            PipeData pipe;
            if (!cache.TryGetPipe(step.NodeId, out pipe) || pipe.Endpoints == null)
                return "";
            for (int i = 0; i < pipe.Endpoints.Count; i++)
            {
                var ep = pipe.Endpoints[i];
                if (ep == null)
                    continue;
                Guid pocId = ep.PocInstanceId;
                if (pocId == Guid.Empty && ep.NormalizedTarget.HasValue)
                    pocId = ep.NormalizedTarget.Value;
                value = PocHookup(cache, pocId);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            return "";
        }

        /// <summary>
        /// S5D HookupNumber/PocNo의 OWNERID는 ConnectionPointInstanceLog.InstanceID가 아니라 PocID(PointID)다.
        /// ConnectorUse 호환을 위해 InstanceID도 먼저 보고, 그 다음 PointID를 본다.
        /// </summary>
        private static string PocHookup(IGraphCache cache, Guid pocInstanceId)
        {
            if (pocInstanceId == Guid.Empty)
                return "";
            string value = Prop(cache, pocInstanceId, false);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            PocData poc;
            if (!cache.TryGetPoc(pocInstanceId, out poc) || poc == null || poc.PointID == Guid.Empty)
                return "";
            return Prop(cache, poc.PointID, false);
        }

        private static string Prop(IGraphCache cache, Guid ownerId, bool pipeNumber)
        {
            var dp = cache.GetDynamicProperties(ownerId);
            if (dp == null)
                return "";
            return (pipeNumber ? dp.PipeNumber : dp.HookupNumber) ?? "";
        }

        // [DEBUG pipe number] 이 메서드 전체를 주석 처리해도 된다. 호출부 상수도 같이 끈다.
        private static void LogPipeNumberLookup(IGraphCache cache, TraceResult result, int num, TraceStep step, Guid endPocId, Guid attributeOwner, string pipeNumber)
        {
            bool takeoff = step.NodeType != null && step.NodeType.Equals("Takeoff", StringComparison.OrdinalIgnoreCase);
            TakeoffData tof = null;
            if (takeoff)
                cache.TryGetTakeoff(step.NodeId, out tof);
            var dp = attributeOwner == Guid.Empty ? null : cache.GetDynamicProperties(attributeOwner);
            string hit = dp == null ? "cache-miss" : (string.IsNullOrEmpty(dp.PipeNumber) ? "cache-row-blank" : "cache-hit");
            string sql = PipeNumberSql(step, endPocId, attributeOwner, tof);
            Log.Information(
                "[DDW pipe number] equip={Equip} num={Num} type={Type} name={Name} step={Step} endPoc={EndPoc} owner={Owner} cache={Hit} value={Value} takeoffPoc={TofPoc} duct={Duct} walkPipe={Walk}\n{Sql}",
                result == null ? "" : (result.StartEquipmentTag ?? ""),
                num,
                step.NodeType ?? "",
                step.NodeName ?? "",
                Id(step.NodeId),
                Id(endPocId),
                Id(attributeOwner),
                hit,
                pipeNumber ?? "",
                tof == null ? "" : Id(tof.PocId),
                tof == null ? "" : Id(tof.DuctPipeId),
                tof == null ? "" : Id(tof.PipeId),
                sql);
        }

        private static string PipeNumberSql(TraceStep step, Guid endPocId, Guid attributeOwner, TakeoffData takeoff)
        {
            string from = DdwLine.CatalogPrefix() + ".dbo.TB_ATTRIBUTES";
            string pocFrom = DdwLine.CatalogPrefix() + ".dbo.TB_POCINSTANCES";
            var sb = new StringBuilder();
            sb.AppendLine("-- [DDW pipe number] SSMS. live는 version_sequence < 1000000000. id는 캐시에 있는 DDW id만 적는다.");
            if (attributeOwner != Guid.Empty)
            {
                sb.AppendLine(AttributeSql(from, "S5_LATERAL_NUMBER", attributeOwner));
            }
            else
            {
                sb.AppendLine("-- owner id가 비어 속성 조회를 만들지 않았다.");
            }
            if (takeoff != null && takeoff.PocId != Guid.Empty)
            {
                sb.AppendLine("-- takeoff poc의 tag");
                sb.AppendLine(AttributeSql(from, "tag", takeoff.PocId));
                sb.AppendLine("-- takeoff poc에서 connected poc를 한 번만 따라가 owner의 S5_LATERAL_NUMBER를 본다. duct pipe 객체는 캐시에 없다.");
                sb.Append("SELECT p.INSTANCE_ID AS takeoff_poc, p.CONNECTED_POC_ID, nxt.OWNER_INSTANCE_ID AS connected_owner, a.ATTRIBUTE_VAL AS pipe_number FROM ");
                sb.Append(pocFrom);
                sb.Append(" p LEFT JOIN ");
                sb.Append(pocFrom);
                sb.Append(" nxt ON CONVERT(uniqueidentifier, nxt.INSTANCE_ID) = CONVERT(uniqueidentifier, p.CONNECTED_POC_ID) AND nxt.version_sequence < 1000000000 LEFT JOIN ");
                sb.Append(from);
                sb.Append(" a ON CONVERT(uniqueidentifier, a.OWNER_ID) = CONVERT(uniqueidentifier, nxt.OWNER_INSTANCE_ID) AND a.ATTRIBUTE_NM = 'S5_LATERAL_NUMBER' AND a.version_sequence < 1000000000 WHERE p.version_sequence < 1000000000 AND CONVERT(uniqueidentifier, p.INSTANCE_ID) = '");
                sb.Append(Id(takeoff.PocId));
                sb.AppendLine("';");
            }
            if (takeoff == null && endPocId != Guid.Empty && endPocId != attributeOwner)
            {
                sb.AppendLine("-- 비교용. tag와 connection tag의 주인인 poc. pipe number에는 쓰지 않는다.");
                sb.AppendLine(AttributeSql(from, "tag", endPocId));
                sb.AppendLine(AttributeSql(from, "ConnectionTag", endPocId));
            }
            if (step != null && step.NodeId != Guid.Empty && step.NodeId != attributeOwner)
            {
                sb.AppendLine("-- 비교용. 스텝 객체 id가 owner와 다를 때.");
                sb.AppendLine(AttributeSql(from, "S5_LATERAL_NUMBER", step.NodeId));
            }
            return sb.ToString();
        }

        private static string AttributeSql(string from, string attributeName, Guid ownerId)
        {
            return "SELECT a.OWNER_ID, a.ATTRIBUTE_NM, a.ATTRIBUTE_VAL FROM " + from
                + " a WHERE a.version_sequence < 1000000000 AND a.ATTRIBUTE_NM = '" + attributeName
                + "' AND CONVERT(uniqueidentifier, a.OWNER_ID) = '" + Id(ownerId) + "';";
        }

        private static string Id(Guid id)
        {
            return DdwId.Text(id);
        }
    }
}
