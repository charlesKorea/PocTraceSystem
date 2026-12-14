using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Infrastructure.Data;
using PocTrace.Core.Models;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PocTrace.Core.Engine.Logic
{
    public partial class TraceAlgorithm
    {
        private class TraceState
        {
            public Guid? CurrentOutlet { get; set; }
            public List<TraceStep> Steps { get; set; }
            public HashSet<Guid> VisitedNodes { get; set; } 
            public int AccumulatedLength { get; set; }
        }
        private void LogDetailed(string messageTemplate, params object[] propertyValues)
        {
            if (EnableDetailedDebug)
            {
                int threadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
                _logger.Information($"[Thread-{threadId}] {messageTemplate}", propertyValues);
            }
        }

        private bool IsDdwLine()
        {
            return DdwLine.IsCacheKey(_cache.DbName);
        }

        /// <summary>
        /// S5D는 TakeoffId만 본다. DDW는 takeoff 배관 id 또는 damper/duct 쪽 POC id를 본다.
        /// POC 사전과 id가 겹쳐도 takeoff가 먼저다.
        /// </summary>
        private bool TryResolveTakeoff(Guid id, out TakeoffData takeoff)
        {
            if (_cache.TryGetTakeoff(id, out takeoff) && takeoff != null)
                return true;
            if (IsDdwLine() && _cache.TryGetTakeoffByPoc(id, out takeoff) && takeoff != null)
                return true;
            takeoff = null;
            return false;
        }

        /// <summary>
        /// DDW: 날배관이 takeoff(17301768) 스텁 id로 들어오면 TOF로 끝내지 않고
        /// 반대쪽 일반 배관으로 이어 간다. damper/duct POC(ByPoc) 도착은 TOF 유지.
        /// </summary>
        private bool TryContinuePastDdwTakeoffStub(
            TakeoffData takeoff,
            TraceState state,
            Queue<TraceState> queue,
            List<TraceStep> currentSteps,
            TraceStep lastStep,
            int currentLen)
        {
            if (!IsDdwLine() || takeoff == null || state == null || queue == null)
                return false;
            if (lastStep == null
                || string.IsNullOrEmpty(lastStep.NodeType)
                || lastStep.NodeType.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            // ByPoc(시맨틱 damper POC)로 온 경우는 스텁 통과가 아니다.
            if (takeoff.PocId != Guid.Empty
                && state.CurrentOutlet.HasValue
                && state.CurrentOutlet.Value == takeoff.PocId)
                return false;
            if (!state.CurrentOutlet.HasValue || state.CurrentOutlet.Value != takeoff.TakeoffId)
                return false;

            var nextPipes = takeoff.OrdinaryPipeIds;
            if (nextPipes == null || nextPipes.Length == 0)
            {
                if (takeoff.PipeId == Guid.Empty)
                    return false;
                nextPipes = new[] { takeoff.PipeId };
            }

            bool enqueued = false;
            var visited = state.VisitedNodes ?? new HashSet<Guid>();
            if (!visited.Contains(takeoff.TakeoffId))
                visited.Add(takeoff.TakeoffId);

            for (int i = 0; i < nextPipes.Length; i++)
            {
                Guid pipeId = nextPipes[i];
                if (pipeId == Guid.Empty || visited.Contains(pipeId))
                    continue;
                PipeData ignore;
                if (!_cache.TryGetPipe(pipeId, out ignore))
                    continue;
                queue.Enqueue(new TraceState
                {
                    CurrentOutlet = pipeId,
                    Steps = CloneSteps(currentSteps),
                    VisitedNodes = new HashSet<Guid>(visited),
                    AccumulatedLength = currentLen
                });
                enqueued = true;
                LogDetailed(
                    "  🛤️ [DDW Takeoff stub] 날배관→Takeoff({Id}) 통과, 이어지는 배관 {Pipe} 큐 등록.",
                    takeoff.TakeoffId, pipeId);
            }

            return enqueued;
        }

        private bool IsCapName(string targetNodeName, string targetDiv, string targetSubDiv1, string targetSubDiv2, string qCode = null)
        {
            if (IsDdwLine())
            {
                // Name(DISPLAY_NM) 또는 QCode(카탈로그)에서 Cap / blind+flange 판정.
                // 구 캐시는 Name=INSTANCE_NM(bulk-060)이라 QCode·재캐시 후 DISPLAY_NM이 필요하다.
                if (DdwCapRule.IsCap(targetNodeName, targetDiv, targetSubDiv1, targetSubDiv2))
                    return true;
                if (DdwCapRule.IsBlindFlange(qCode) || DdwCapRule.IsCap(qCode ?? "", targetDiv, targetSubDiv1, targetSubDiv2))
                {
                    LogDetailed("    └─ ⚠️ [IsCapName/DDW] CAP (QCode/catalog): {QCode}", qCode ?? "");
                    return true;
                }
                return false;
            }
            if (string.IsNullOrEmpty(targetNodeName)) return false;
            if (targetNodeName.IndexOf("TEE", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (targetNodeName.IndexOf("Nozzle", StringComparison.OrdinalIgnoreCase) >= 0 &&
                targetSubDiv2.IndexOf("Nozzle", StringComparison.OrdinalIgnoreCase) >= 0) return false;

            if (targetDiv.IndexOf("equipment", StringComparison.OrdinalIgnoreCase) >= 0) return false;            

            // Blind Flange 피팅(예: blind-kf-flange_sus_nw50 / 구 bulk-057)은 Cap 마감.
            // 이름(또는 QCode)에 blind 와 flange 가 같이 있으면 Cap으로 본다.
            var isCap = string.Equals(targetNodeName, "기타", StringComparison.OrdinalIgnoreCase) 
                   || targetNodeName.IndexOf("Valve Box 80A_B_Valve Box", StringComparison.OrdinalIgnoreCase) >= 0 //26.04.16 WENM03 case
                   || targetNodeName.IndexOf("cap", StringComparison.OrdinalIgnoreCase) >= 0
                   || targetSubDiv1.IndexOf("cap", StringComparison.OrdinalIgnoreCase) >= 0
                   || targetNodeName.IndexOf("vac-030", StringComparison.OrdinalIgnoreCase) >= 0
                   || targetNodeName.IndexOf("vac-012", StringComparison.OrdinalIgnoreCase) >= 0 //x1 taam03 kf-flange cap마감 처리
                   || targetNodeName.IndexOf("vac-013", StringComparison.OrdinalIgnoreCase) >= 0 //x1 slbm01 kf-flange cap마감 처리
                   || IsBlindFlangeCapName(targetNodeName)
                   || IsBlindFlangeCapName(qCode)
                   || (targetNodeName.IndexOf("nw25", StringComparison.OrdinalIgnoreCase) >= 0 && targetNodeName.IndexOf("pot", StringComparison.OrdinalIgnoreCase) >= 0)
                   ;

            if (isCap)
            {
                LogDetailed("    └─ ⚠️ [IsCapName] CAP 이름이 맞음! (Node: {Name}, T.Div: {Div}, T.SDiv1: {SDiv1}, T.SDiv2: {SDiv2})", 
                    targetNodeName, targetDiv, targetSubDiv1, targetSubDiv2);
            }

            return isCap;
        }

        /// <summary>
        /// 피팅 이름에 blind 와 flange 가 함께 있으면 Cap 종단.
        /// S5D/DDW 공통 판정은 <see cref="DdwCapRule.IsBlindFlange"/>.
        /// </summary>
        private static bool IsBlindFlangeCapName(string nodeName)
        {
            return DdwCapRule.IsBlindFlange(nodeName);
        }

                private List<TraceStep> CloneSteps(List<TraceStep> source)
        {
            return source.Select(s => new TraceStep
            {
                StepIndex = s.StepIndex,
                NodeId = s.NodeId,
                NodeName = s.NodeName,
                NodeType = s.NodeType,
                OutletUsed = s.OutletUsed,
                QCode = s.QCode, 
                Length = s.Length,
                HookupNumber = s.HookupNumber,
                // [신규] 작업자 정보 복사
                OpTime = s.OpTime,
                UserName = s.UserName,
                CompanyName = s.CompanyName
            }).ToList();
        }

        private TraceResult CreateResult(string startTag, PocData startPoc, EndPointType type, ValidationStatus status, List<TraceStep> steps, int totalLength, 
            string endName, Guid? endPocId)
        {
            var result = new TraceResult
            {
                StartEquipmentTag = startTag,
                StartPocId = startPoc.InstanceId,
                EndPocId = endPocId, 
                EndType = type,
                IsMatched = status, 
                TotalLength = totalLength, 
                Steps = steps,
                EndName = endName ?? type.ToString(),
                TracedAt = DateTime.Now
            };

            string symbol;
            switch (type)
            {
                case EndPointType.Nozzle:
                    symbol = "🟢";
                    break;
                case EndPointType.Equipment:
                    symbol = "🔵";
                    break;
                case EndPointType.Cap:
                    symbol = "🟠";
                    break;
                case EndPointType.Broken:
                    symbol = "🔴"; 
                    break;
                case EndPointType.Empty:
                    symbol = "⚪"; 
                    break;
                case EndPointType.Takeoff:
                    symbol = "🟣"; 
                    break;
                case EndPointType.DataError:
                    symbol = "⚫"; 
                    break;
                default:
                    symbol = "❓";
                    break;
            }

            string statusStr = type == EndPointType.Broken ? "ING" : type.ToString().ToUpper();
            LogDetailed($"  {symbol} [RESULT: {statusStr}] 최종 상태 기록 완료! (EndName: {result.EndName}, EndPocId: {endPocId})");

            return result;
        }
    }
}
