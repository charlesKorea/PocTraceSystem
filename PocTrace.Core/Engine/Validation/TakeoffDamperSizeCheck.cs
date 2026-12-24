using System;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Validation
{
    /// <summary>
    /// TOF에서 Takeoff Size와 연결 Damper POC Size를 mm 정수로 대조한다.
    /// 구 캐시(Size=0)이거나 Damper POC를 못 찾으면 건너뛴다.
    /// </summary>
    public static class TakeoffDamperSizeCheck
    {
        public static bool TryMismatch(
            IGraphCache cache,
            TraceResult result,
            out string feedback)
        {
            feedback = null;
            if (cache == null || result == null)
                return false;

            TakeoffData takeoff;
            if (!TryResolveTakeoff(cache, result, out takeoff) || takeoff == null)
                return false;
            if (takeoff.Size <= 0)
                return false;

            PocData damperPoc;
            if (!cache.TryGetConnectedDamperPoc(takeoff, out damperPoc) || damperPoc == null)
                return false;
            if (damperPoc.Size <= 0)
                return false;

            int takeoffMm = ToMm(takeoff.Size);
            int damperMm = ToMm(damperPoc.Size);
            if (takeoffMm <= 0 || damperMm <= 0 || takeoffMm == damperMm)
                return false;

            feedback = " [TOF] Damper size:" + damperMm + "mm != Takeoff size:" + takeoffMm + "mm ";
            return true;
        }

        public static int ToMm(double size)
        {
            if (size <= 0)
                return 0;
            return (int)Math.Round(size, 0, MidpointRounding.AwayFromZero);
        }

        private static bool TryResolveTakeoff(IGraphCache cache, TraceResult result, out TakeoffData takeoff)
        {
            takeoff = null;
            Guid endId = result.EndPocId ?? Guid.Empty;
            if (endId != Guid.Empty)
            {
                if (cache.TryGetTakeoff(endId, out takeoff) && takeoff != null)
                    return true;
                if (cache.TryGetTakeoffByPoc(endId, out takeoff) && takeoff != null)
                    return true;
            }

            if (result.TargetNodeGUID != Guid.Empty)
            {
                if (cache.TryGetTakeoff(result.TargetNodeGUID, out takeoff) && takeoff != null)
                    return true;
                if (cache.TryGetTakeoffByPoc(result.TargetNodeGUID, out takeoff) && takeoff != null)
                    return true;
            }

            if (result.Steps == null)
                return false;
            for (int i = result.Steps.Count - 1; i >= 0; i--)
            {
                var step = result.Steps[i];
                if (step == null || string.IsNullOrEmpty(step.NodeType))
                    continue;
                if (!string.Equals(step.NodeType, "Takeoff", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (cache.TryGetTakeoff(step.NodeId, out takeoff) && takeoff != null)
                    return true;
            }
            return false;
        }
    }
}
