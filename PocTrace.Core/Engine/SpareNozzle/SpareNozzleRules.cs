using System;
using System.Collections.Generic;
using System.Linq;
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
        public const double MinRadiusMm = 1000.0;
        public const double MaxRadiusMm = 500000.0;

        public const double DefaultTileMm = 5000.0;

        public static double ClampRadiusMm(double radiusMm)
        {
            if (!(radiusMm > 0))
                return DefaultRadiusMm;
            if (radiusMm < MinRadiusMm)
                return MinRadiusMm;
            if (radiusMm > MaxRadiusMm)
                return MaxRadiusMm;
            return radiusMm;
        }

        public static bool IsNozzleTargetEquipment(NodeInfo node)
        {
            return EquipmentExcludeReason(node) == null;
        }

        /// <summary>설비 단위 Matching 제외 사유. 대상이면 null.
        /// Subdivision1이 3-template이 아니면 대상(Name template·Delete 제외 유지). UT Group 제외는 POC 단위.</summary>
        public static string EquipmentExcludeReason(NodeInfo node)
        {
            if (node == null || node.Type != NodeType.Equipment)
                return "NotPipeDesignPoc";
            if (IsDeleteConstruction(node.ConstructionCode))
                return "DeleteConstruction";
            if (IsTemplateExcluded(node))
                return "TemplateExcluded";
            return null;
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

        /// <summary>
        /// BIM_DESIGN_INFO 형식: 건설코드_노즐번호 (마지막 '_' 기준).
        /// 예: SPARE_012, X2FAFD10-03_055.
        /// </summary>
        public static bool TryParseBdi(string bimDesignInfo, out string constructionCode, out string nozzleNumber)
        {
            constructionCode = null;
            nozzleNumber = null;
            if (string.IsNullOrWhiteSpace(bimDesignInfo))
                return false;
            string s = bimDesignInfo.Trim();
            int idx = s.LastIndexOf('_');
            if (idx <= 0 || idx >= s.Length - 1)
                return false;
            constructionCode = s.Substring(0, idx).Trim();
            nozzleNumber = s.Substring(idx + 1).Trim();
            return constructionCode.Length > 0 && nozzleNumber.Length > 0;
        }

        public static bool IsSpareBdi(string bimDesignInfo)
        {
            string code;
            string num;
            if (!TryParseBdi(bimDesignInfo, out code, out num))
                return false;
            return string.Equals(code, "SPARE", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsBdiConstructionMatch(string equipConstructionCode, string bimDesignInfo)
        {
            if (string.IsNullOrWhiteSpace(equipConstructionCode))
                return false;
            string code;
            string num;
            if (!TryParseBdi(bimDesignInfo, out code, out num))
                return false;
            return string.Equals(equipConstructionCode.Trim(), code, StringComparison.OrdinalIgnoreCase);
        }

        public static string BdiConstructionCode(string bimDesignInfo)
        {
            string code;
            string num;
            return TryParseBdi(bimDesignInfo, out code, out num) ? code : null;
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

        /// <summary>
        /// Pipe 검수와 같이 노즐 연결 대상이 아닌 UT Group.
        /// exhaust / foreline / electric / 5d-vac(텍스트 포함) 제외.
        /// </summary>
        public static bool IsExcludedUtGroup(string utilityGroupName)
        {
            if (string.IsNullOrWhiteSpace(utilityGroupName))
                return false;
            string g = utilityGroupName.Trim();
            if (ContainsIgnoreCase(g, "exhaust"))
                return true;
            if (ContainsIgnoreCase(g, "electric"))
                return true;
            string norm = NormalizeForeline(g);
            if (norm.IndexOf("foreline", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            // 5d-vac (하이픈·공백 변형 포함)
            if (ContainsIgnoreCase(g, "5d-vac") || ContainsIgnoreCase(norm, "5dvac"))
                return true;
            return false;
        }

        /// <summary>Matching 제외 사유 코드. 대상이면 null.</summary>
        public static string MatchingExcludeReason(PocData poc)
        {
            if (poc == null)
                return "NotPipeDesignPoc";
            if (IsExcludedUtGroup(poc.UtilityGroupName))
                return "ExcludedUtGroup";
            if (IsUnusedPocName(poc.PocName))
                return "UnusedPocName";
            if (!HasValidCoords(poc))
                return "InvalidCoords";
            return null;
        }

        /// <summary>필터 목록용. "(empty)"·공백 UT/UG 이름은 제외.</summary>
        public static bool IsFilterLabelEmpty(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                return true;
            string s = label.Trim();
            return string.Equals(s, "(empty)", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "empty", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Matching 대상 설비 POC: 배관설계가 노즐 연결이 필요한 POC.
        /// exhaust/foreline/electric/5d-vac UT Group·좌표 0,0,0·POC Name에 미사용 제외.
        /// </summary>
        public static bool IsMatchingTargetEquipPoc(PocData poc)
        {
            return MatchingExcludeReason(poc) == null;
        }

        /// <summary>설비 POC Name에 "미사용" 포함 시 Matching 제외.</summary>
        public static bool IsUnusedPocName(string pocName)
        {
            return ContainsIgnoreCase(pocName, "미사용");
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

        /// <summary>Hitmap Spare: BDI 건설코드가 SPARE. v15 이하는 ConnTag spare/빈값 fallback.</summary>
        public static bool IsHitmapSparePoc(PocData poc, NodeType ownerType)
        {
            if (poc == null || ownerType != NodeType.Nozzle)
                return false;
            if (IsExcludedUtGroup(poc.UtilityGroupName))
                return false;
            if (!IsOutletEmpty(poc))
                return false;
            if (!string.IsNullOrWhiteSpace(poc.BimDesignInfo))
                return IsSpareBdi(poc.BimDesignInfo);
            return IsSpareOrEmptyConn(poc.ReferenceTag);
        }

        /// <summary>Matching 후보: outlet 빈 노즐. BDI 있으면 허용, 없으면 ConnTag spare/빈값.</summary>
        public static bool IsEmptyNozzlePoc(PocData poc, NodeType ownerType)
        {
            if (poc == null || ownerType != NodeType.Nozzle)
                return false;
            if (IsExcludedUtGroup(poc.UtilityGroupName))
                return false;
            if (!IsOutletEmpty(poc))
                return false;
            if (!string.IsNullOrWhiteSpace(poc.BimDesignInfo))
                return true;
            return IsSpareOrEmptyConn(poc.ReferenceTag);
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
            Dictionary<string, Dictionary<string, string>> utMap,
            IReadOnlyDictionary<string, HashSet<string>> compatibleNames = null)
        {
            string a = (equipUt ?? string.Empty).Trim();
            string b = (nozzleUt ?? string.Empty).Trim();
            if (a.Length == 0 || b.Length == 0)
                return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return true;
            if (UtMapAlias.CompatibleNamesMatch(a, b, compatibleNames))
                return true;
            if (utMap == null || utMap.Count == 0)
                return false;
            foreach (var group in utMap.Values)
            {
                if (group == null)
                    continue;
                string mappedA;
                string mappedB;
                bool hasA = group.TryGetValue(a, out mappedA);
                bool hasB = group.TryGetValue(b, out mappedB);
                // A→B 또는 B→A
                if (hasA && string.Equals(mappedA, b, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (hasB && string.Equals(mappedB, a, StringComparison.OrdinalIgnoreCase))
                    return true;
                // 둘 다 같은 표준 UT로 매핑
                if (hasA && hasB
                    && !string.IsNullOrWhiteSpace(mappedA)
                    && string.Equals(mappedA, mappedB, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 설비 POC UT의 Mapping UT. TB_UTILITY_COMPATIBLE 양방향과 UT map alias를 모아 쉼표로 잇는다.
        /// </summary>
        public static string JoinMappedUtilityNames(
            string utility,
            Dictionary<string, Dictionary<string, string>> utMap,
            IReadOnlyDictionary<string, HashSet<string>> compatibleNames)
        {
            string ut = (utility ?? string.Empty).Trim();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ut.Length == 0)
                return "";
            HashSet<string> compat;
            if (compatibleNames != null
                && compatibleNames.TryGetValue(ut, out compat)
                && compat != null)
            {
                foreach (string name in compat)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        names.Add(name.Trim());
                }
            }
            if (utMap != null)
            {
                foreach (var group in utMap.Values)
                {
                    if (group == null)
                        continue;
                    string mapped;
                    if (group.TryGetValue(ut, out mapped) && !string.IsNullOrWhiteSpace(mapped))
                        names.Add(mapped.Trim());
                    foreach (var kv in group)
                    {
                        if (kv.Key == null || string.IsNullOrWhiteSpace(kv.Value))
                            continue;
                        if (string.Equals(kv.Value.Trim(), ut, StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(kv.Key))
                            names.Add(kv.Key.Trim());
                    }
                }
            }
            names.Remove(ut);
            var visible = new List<string>();
            var bim = new List<string>();
            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                if (name.IndexOf("미사용", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                visible.Add(name);
                if (name.IndexOf("ut group bim", StringComparison.OrdinalIgnoreCase) >= 0)
                    bim.Add(name);
            }
            var pick = bim.Count > 0 ? bim : visible;
            if (pick.Count == 0)
                return "";
            return string.Join(", ", pick.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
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

        /// <summary>
        /// Subdivision1 배지 글자. main→M, sub→S. 선행 숫자·구분자 뒤 첫 영문 대문자.
        /// </summary>
        public static string Sub1BadgeLetter(string sub1Name)
        {
            string s = (sub1Name ?? string.Empty).Trim();
            if (s.Length == 0) return "?";
            int i = 0;
            while (i < s.Length
                && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '_' || s[i] == ' ' || s[i] == '.'))
                i++;
            for (int j = i; j < s.Length; j++)
            {
                if (char.IsLetter(s[j]))
                    return char.ToUpperInvariant(s[j]).ToString();
            }
            for (int j = 0; j < s.Length; j++)
            {
                if (char.IsLetter(s[j]))
                    return char.ToUpperInvariant(s[j]).ToString();
            }
            return "?";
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
                case "UnusedPocName": return "POC Name 미사용 제외";
                case "ExcludedUtGroup": return "UT Group exhaust/foreline/electric/5d-vac 제외";
                case "InvalidCoords": return "POC 좌표 없음(0,0,0)";
                case "NoCandidateInRadius": return "반경 내 빈 노즐 없음";
                case "CapacityExhausted": return "노즐 Size 용량 초과";
                case "NotPipeDesignPoc": return "배관설계 노즐연결 대상 아님";
                default: return reason;
            }
        }
    }
}
