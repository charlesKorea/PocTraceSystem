using System;
using System.Collections.Generic;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Enums;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>VOC 빈 노즐 매칭용 pure 규칙. NozzleStartResolver와 조건을 공유하지 않는다.</summary>
    public static class SpareNozzleRules
    {
        /// <summary>캐시 좌표는 mm로 보고 50 m = 50000.</summary>
        public const double DefaultRadiusMm = 50000.0;

        public const double DefaultTileMm = 5000.0;

        public static bool IsNozzleTargetEquipment(NodeInfo node)
        {
            if (node == null || node.Type != NodeType.Equipment)
                return false;
            if (IsDeleteConstruction(node.ConstructionCode))
                return false;
            if (IsTemplateExcluded(node))
                return false;
            string sub1 = node.Sub1Name ?? string.Empty;
            return ContainsIgnoreCase(sub1, "main") || ContainsIgnoreCase(sub1, "sub");
        }

        /// <summary>Sub1이 3-template 이거나 Name에 template 포함.</summary>
        public static bool IsTemplateExcluded(NodeInfo node)
        {
            if (node == null)
                return true;
            string sub1 = (node.Sub1Name ?? string.Empty).Trim();
            if (string.Equals(sub1, "3-template", StringComparison.OrdinalIgnoreCase))
                return true;
            return ContainsIgnoreCase(node.Name, "template");
        }

        public static bool IsBdiConstructionMatch(string equipCode, string nozzleCode)
        {
            if (string.IsNullOrWhiteSpace(equipCode) || string.IsNullOrWhiteSpace(nozzleCode))
                return false;
            return string.Equals(equipCode.Trim(), nozzleCode.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsDeleteConstruction(string constructionCode)
        {
            return ContainsIgnoreCase(constructionCode, "delete");
        }

        public static bool IsSpareOrEmptyConn(string referenceTag)
        {
            if (string.IsNullOrWhiteSpace(referenceTag))
                return true;
            return referenceTag.IndexOf("spare", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsOutletEmpty(PocData poc)
        {
            return poc == null || !poc.Outlet.HasValue || poc.Outlet.Value == Guid.Empty;
        }

        public static bool IsExcludedUtGroup(string utilityGroupName)
        {
            if (string.IsNullOrWhiteSpace(utilityGroupName))
                return false;
            string g = utilityGroupName.Trim();
            if (ContainsIgnoreCase(g, "exhaust"))
                return true;
            string norm = NormalizeForeline(g);
            return norm.IndexOf("foreline", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string NormalizeForeline(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            var chars = new char[text.Length];
            int n = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ' || c == '-' || c == '_')
                    continue;
                chars[n++] = c;
            }
            return new string(chars, 0, n);
        }

        public static bool IsEmptyNozzlePoc(PocData poc, NodeType ownerType)
        {
            if (poc == null || ownerType != NodeType.Nozzle)
                return false;
            if (IsExcludedUtGroup(poc.UtilityGroupName))
                return false;
            if (!IsSpareOrEmptyConn(poc.ReferenceTag))
                return false;
            return IsOutletEmpty(poc);
        }

        public static bool HasValidCoords(PocData poc)
        {
            if (poc == null)
                return false;
            if (double.IsNaN(poc.PosX) || double.IsNaN(poc.PosY) || double.IsNaN(poc.PosZ))
                return false;
            if (double.IsInfinity(poc.PosX) || double.IsInfinity(poc.PosY) || double.IsInfinity(poc.PosZ))
                return false;
            return !(poc.PosX == 0 && poc.PosY == 0 && poc.PosZ == 0);
        }

        public static double Distance3D(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            double dz = z1 - z2;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>노즐이 받을 수 있는 설비 POC 슬롯 수. Size&lt;=0 이면 1.</summary>
        public static int SizeCapacity(double nozzleSize, double equipPocSize)
        {
            if (nozzleSize <= 0)
                return 1;
            if (equipPocSize <= 0)
                return 1;
            if (equipPocSize > nozzleSize)
                return 0;
            int slots = (int)Math.Floor(nozzleSize / equipPocSize + 1e-9);
            return slots < 1 ? 0 : slots;
        }

        public static bool UtNamesMatch(
            string equipUt,
            string nozzleUt,
            Dictionary<string, Dictionary<string, string>> utMap)
        {
            string a = (equipUt ?? string.Empty).Trim();
            string b = (nozzleUt ?? string.Empty).Trim();
            if (a.Length == 0 || b.Length == 0)
                return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return true;
            if (utMap == null || utMap.Count == 0)
                return false;
            foreach (var group in utMap.Values)
            {
                if (group == null)
                    continue;
                string mapped;
                if (group.TryGetValue(a, out mapped)
                    && string.Equals(mapped, b, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (group.TryGetValue(b, out mapped)
                    && string.Equals(mapped, a, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static Dictionary<string, Dictionary<string, string>> ResolveUtMap(IGraphCache cache)
        {
            if (cache == null)
                return new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            return UtMapAlias.Resolve(cache.UtilityMaps, cache.DbName);
        }

        public static int ConnectionScore(double distanceMm, double nozzleSize, double equipSize, double dzMm)
        {
            double score = 100.0;
            if (distanceMm > DefaultRadiusMm)
                score -= 40;
            else
                score -= 40.0 * (distanceMm / DefaultRadiusMm);

            int cap = SizeCapacity(nozzleSize, equipSize);
            if (cap <= 0)
                score -= 35;
            else if (nozzleSize > 0 && equipSize > 0)
            {
                double ratio = nozzleSize / equipSize;
                if (ratio < 1.5)
                    score -= 10;
                else if (ratio > 8)
                    score -= 8;
            }

            double absDz = Math.Abs(dzMm);
            if (absDz > 3000)
                score -= 15;
            else if (absDz > 1000)
                score -= 8;

            if (score < 0)
                score = 0;
            if (score > 100)
                score = 100;
            return (int)Math.Round(score);
        }

        public static bool ContainsIgnoreCase(string text, string token)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(token))
                return false;
            return text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsMainSub1(string sub1Name)
        {
            return ContainsIgnoreCase(sub1Name, "main");
        }

        public static string StatusKo(SpareMatchStatus status)
        {
            switch (status)
            {
                case SpareMatchStatus.Matched: return "매칭";
                case SpareMatchStatus.Skipped: return "제외";
                case SpareMatchStatus.Unmatched: return "미매칭";
                default: return status.ToString();
            }
        }

        public static string ReasonKo(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return "";
            switch (reason)
            {
                case "DeleteConstruction": return "건설코드 Delete 제외";
                case "Sub1NotMainOrSub": return "Sub1에 main/sub 없음";
                case "TemplateExcluded": return "3-template 또는 명칭 template 제외";
                case "NoPocs": return "설비 POC 없음";
                case "ExcludedUtGroup": return "UT Group exhaust/foreline 제외";
                case "InvalidCoords": return "POC 좌표 없음(0,0,0)";
                case "NoCandidateInRadius": return "반경 내 빈 노즐 없음";
                case "CapacityExhausted": return "노즐 Size 용량 초과";
                default: return reason;
            }
        }
    }
}
