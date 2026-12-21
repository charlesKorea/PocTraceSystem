using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FuzzySharp;
using FuzzySharp.PreProcess;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Models;

namespace PocTrace.Web
{
    /// <summary>
    /// 규칙 + FuzzySharp로 사용자 문장의 의도만 고른다.
    /// 검수 숫자와 Tag 사실은 GraphCache·현재 Job에서만 읽는다.
    /// </summary>
    internal static class ChatAssist
    {
        public const int FuzzyMinScore = 70;
        private static readonly Regex TagRx = new Regex(
            @"[A-Za-z0-9][A-Za-z0-9._/\-]{2,}",
            RegexOptions.Compiled);
        private static readonly HashSet<string> SkipTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "FAIL", "PASS", "CACHE", "PIPE", "HTML", "EXCEL", "TRACE", "LINE",
            "POC", "BIM", "TAG", "ADMIN", "X1", "X2", "PH1", "PH2", "X2_M", "X2-M"
        };

        public sealed class Match
        {
            public string Intent;
            public string Tag;
            public int Score;
            public string How;
        }

        public static Match Classify(string text)
        {
            var match = new Match { Intent = "unknown", Score = 0, How = "none" };
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
                return match;

            match.Tag = ExtractTag(raw);
            string norm = Normalize(raw);

            string keyword = KeywordIntent(norm, match.Tag);
            if (keyword != null)
            {
                match.Intent = keyword;
                match.Score = 100;
                match.How = "keyword";
                return match;
            }

            string fuzzyIntent;
            int fuzzyScore;
            FuzzyIntent(norm, out fuzzyIntent, out fuzzyScore);
            if (fuzzyScore >= FuzzyMinScore)
            {
                match.Intent = fuzzyIntent;
                match.Score = fuzzyScore;
                match.How = "fuzzy";
                return match;
            }

            if (!string.IsNullOrEmpty(match.Tag))
            {
                match.Intent = ContainsIssueWord(norm) ? "issue" : "tag";
                match.Score = 80;
                match.How = "tag";
            }
            return match;
        }

        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var sb = new StringBuilder(text.Length);
            foreach (char ch in text.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.' || ch == '/')
                    sb.Append(ch);
                else
                    sb.Append(' ');
            }
            string joined = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            string[] parts = joined.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
                parts[i] = StripParticle(parts[i]);
            return string.Join(" ", parts);
        }

        public static string ExtractTag(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            foreach (System.Text.RegularExpressions.Match tagMatch in TagRx.Matches(text))
            {
                string value = tagMatch.Value.Trim('.', '-', '_', '/');
                if (value.Length < 3 || SkipTags.Contains(value))
                    continue;
                if (Regex.IsMatch(value, @"^\d+$"))
                    continue;
                return value;
            }
            return null;
        }

        private static string KeywordIntent(string norm, string tag)
        {
            if (ContainsAny(norm, "저장", "save", "保存", "hookupresult"))
                return "save";
            if (ContainsAny(norm, "기록", "history", "历史", "이력"))
                return "history";
            if (ContainsAny(norm, "권한", "라이선스", "license", "许可", "admin"))
                return "license";
            if (ContainsAny(norm, "사용법", "어떻게", "방법", "도움", "help", "怎么", "如何", "用法"))
                return "help";
            if (!string.IsNullOrEmpty(tag) && ContainsIssueWord(norm))
                return "issue";
            if (ContainsAny(norm, "fail", "실패", "불량", "이슈 설비", "문제 설비", "问题设备", "不合格"))
                return string.IsNullOrEmpty(tag) ? "fail" : "issue";
            if (!string.IsNullOrEmpty(tag) && ContainsAny(norm, "있", "찾", "조회", "tag", "설비", "건설", "있어", "있나", "cache", "캐시", "缓存"))
                return "tag";
            if (ContainsAny(norm, "cache", "캐시", "缓存", "로드됐", "올렸", "불러"))
                return "cache";
            return null;
        }

        private static void FuzzyIntent(string norm, out string intent, out int score)
        {
            intent = "unknown";
            score = 0;
            foreach (var pair in Examples)
            {
                int best = 0;
                foreach (string example in pair.Value)
                {
                    int one = Fuzz.TokenSetRatio(norm, Normalize(example), PreprocessMode.None);
                    if (one > best)
                        best = one;
                }
                if (best > score)
                {
                    score = best;
                    intent = pair.Key;
                }
            }
        }

        private static readonly Dictionary<string, string[]> Examples = new Dictionary<string, string[]>
        {
            { "cache", new[] {
                "지금 cache 상태", "캐시 올라왔어", "캐시 상태 알려줘", "cache status",
                "缓存状态", "cache 불러왔어", "메모리 line"
            } },
            { "fail", new[] {
                "fail 설비 알려줘", "이슈 설비", "실패한 설비", "불량 설비",
                "问题设备", "不合格设备", "fail list"
            } },
            { "issue", new[] {
                "이 설비 이슈", "왜 fail이야", "문제 원인", "feedback 알려줘", "什么问题"
            } },
            { "tag", new[] {
                "이 설비 있어", "tag 조회", "건설코드 찾아줘", "设备在不在", "cache에 있나"
            } },
            { "save", new[] {
                "결과 어디에 저장돼", "저장 위치", "excel 어디", "保存位置", "结果在哪"
            } },
            { "help", new[] {
                "사용 방법", "어떻게 써", "뭐부터 해", "怎么用", "如何开始"
            } },
            { "history", new[] {
                "검수 기록", "이전 작업", "내 기록", "检查记录", "历史记录"
            } },
            { "license", new[] {
                "권한이 뭐야", "왜 메뉴가 없어", "라이선스", "没有菜单", "权限"
            } }
        };

        private static bool ContainsIssueWord(string norm)
        {
            return ContainsAny(norm, "이슈", "fail", "문제", "원인", "feedback", "오류", "问题", "原因");
        }

        private static bool ContainsAny(string text, params string[] words)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            for (int i = 0; i < words.Length; i++)
            {
                if (text.IndexOf(words[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string StripParticle(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length < 2)
                return token;
            string[] tails = { "으로", "에서", "에게", "께서", "은", "는", "이", "가", "을", "를", "의", "도", "만", "와", "과" };
            for (int i = 0; i < tails.Length; i++)
            {
                string tail = tails[i];
                if (token.EndsWith(tail, StringComparison.Ordinal) && token.Length > tail.Length + 1)
                    return token.Substring(0, token.Length - tail.Length);
            }
            return token;
        }

        public static object Answer(
            string text,
            string lang,
            string loadedDb,
            DateTime loadedSavedAt,
            bool cacheReady,
            bool extraTools,
            bool isAdmin,
            IGraphCache cache,
            JobRecord job,
            IList<HistoryRow> historyRows)
        {
            bool zh = string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase);
            Match match = Classify(text);
            string intent = match.Intent ?? "unknown";

            if (intent == "help")
                return Reply(intent, match, HelpText(zh), Src(zh, "도움말", "帮助"));
            if (intent == "save")
                return Reply(intent, match, SaveText(zh), Src(zh, "도움말 · 결과 저장", "帮助 · 保存结果"));
            if (intent == "license")
                return Reply(intent, match, LicenseText(zh, extraTools, isAdmin), Src(zh, "라이선스", "许可证"));
            if (intent == "cache")
                return Reply(intent, match, CacheText(zh, loadedDb, loadedSavedAt, cacheReady), Src(zh, "Line 상태", "Line 状态"));
            if (intent == "history")
                return Reply(intent, match, HistoryText(zh, match.Tag, historyRows), Src(zh, "검수 기록", "检查记录"));
            if (intent == "fail")
                return Reply(intent, match, FailText(zh, job), JobSrc(zh, job));
            if (intent == "issue")
                return Reply(intent, match, IssueText(zh, match.Tag, job), JobSrc(zh, job));
            if (intent == "tag")
                return Reply(intent, match, TagText(zh, match.Tag, cacheReady, loadedDb, cache, job),
                    cacheReady ? Src(zh, "GraphCache · " + loadedDb, "GraphCache · " + loadedDb) : Src(zh, "Cache 없음", "无 Cache"));

            return Reply("unknown", match, UnknownText(zh), Src(zh, "규칙형 · 지원 질문만", "规则 · 仅支持的问题"));
        }

        private static object Reply(string intent, Match match, string text, string source)
        {
            return new
            {
                intent,
                tag = match == null ? null : match.Tag,
                score = match == null ? 0 : match.Score,
                how = match == null ? "none" : match.How,
                text,
                source
            };
        }

        private static string HelpText(bool zh)
        {
            return zh
                ? "先选 Line，再点载入 Cache。然后输入 Tag 或建设代码做 Trace。对话可问 Cache 状态、FAIL 设备、Tag 问题、保存位置。"
                : "Line을 고른 뒤 Cache 불러오기를 누르고, Tag 또는 건설코드로 Trace합니다. 대화에서는 Cache 상태, FAIL 설비, Tag 이슈, 저장 위치를 물을 수 있습니다.";
        }

        private static string SaveText(bool zh)
        {
            return zh
                ? "结果保存到 D:\\HookupResult_{用户}_yyyyMMdd，每台设备一个 Excel，另有 Summary 1 个。"
                : "결과 저장은 D:\\HookupResult_{사용자}_yyyyMMdd 에 설비별 Excel과 Summary 1개를 남깁니다.";
        }

        private static string LicenseText(bool zh, bool extraTools, bool isAdmin)
        {
            if (zh)
            {
                return "当前许可证: 拆除/管嘴 " + (extraTools ? "可用" : "不可用")
                    + "，喷嘴分析与 Digital Twin " + (isAdmin ? "可用" : "仅 Admin") + "。";
            }
            return "현재 라이선스: 철거·노즐 " + (extraTools ? "사용 가능" : "사용 불가")
                + ", 노즐 분석·Digital Twin " + (isAdmin ? "사용 가능" : "Admin만") + ".";
        }

        private static string CacheText(bool zh, string loadedDb, DateTime loadedSavedAt, bool cacheReady)
        {
            if (!cacheReady || string.IsNullOrEmpty(loadedDb))
            {
                return zh
                    ? "内存中还没有 Cache。请先选择 Line 并载入 Cache。"
                    : "메모리에 Cache가 없습니다. Line을 고른 뒤 Cache 불러오기를 누르세요.";
            }
            string when = loadedSavedAt == DateTime.MinValue
                ? ""
                : loadedSavedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return zh
                ? loadedDb + " Cache 已在内存中。DB sync " + when + "。"
                : loadedDb + " Cache가 메모리에 있습니다. DB sync " + when + ".";
        }

        private static string FailText(bool zh, JobRecord job)
        {
            if (job == null || job.Summaries == null || job.Summaries.Count == 0)
            {
                return zh
                    ? "还没有本次 Trace 结果。请先完成 Pipe 检查。"
                    : "이번 Trace 결과가 없습니다. Pipe 검수를 먼저 끝내세요.";
            }
            var fails = job.Summaries
                .Where(s => s != null && (s.CountERR > 0 || string.Equals(s.CheckResult, "FAIL", StringComparison.OrdinalIgnoreCase)))
                .Select(s => s.EquipmentTag)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();
            int done = job.Summaries.Count;
            if (fails.Count == 0)
            {
                return zh
                    ? "本次作业 " + done + " 台，没有 FAIL 设备。"
                    : "이번 작업 설비 " + done + "대이며 FAIL 설비는 없습니다.";
            }
            string list = string.Join(", ", fails);
            return zh
                ? "本次作业 " + done + " 台，问题设备 " + fails.Count + " 台: " + list + "。"
                : "이번 작업 설비 " + done + "대 중 이슈 설비 " + fails.Count + "대: " + list + ".";
        }

        private static string IssueText(bool zh, string tag, JobRecord job)
        {
            if (string.IsNullOrEmpty(tag))
                return FailText(zh, job);
            if (job == null)
            {
                return zh ? "还没有本次 Trace 结果。" : "이번 Trace 결과가 없습니다.";
            }
            var issues = (job.Issues ?? new List<TraceIssueView>())
                .Where(i => i != null && string.Equals(i.Tag, tag, StringComparison.OrdinalIgnoreCase))
                .Take(8)
                .ToList();
            EquipmentTraceSummary summary = null;
            if (job.Summaries != null)
            {
                summary = job.Summaries.FirstOrDefault(s =>
                    s != null && string.Equals(s.EquipmentTag, tag, StringComparison.OrdinalIgnoreCase));
            }
            if (summary == null && issues.Count == 0)
            {
                return zh
                    ? tag + " 不在本次结果中。"
                    : tag + " 는 이번 결과에 없습니다.";
            }
            string result = summary == null ? "" : summary.CheckResult;
            if (issues.Count == 0)
            {
                return zh
                    ? tag + " 结果 " + (result.Length == 0 ? "PASS" : result) + "，没有问题行。"
                    : tag + " 검수결과 " + (result.Length == 0 ? "PASS" : result) + "이며 이슈 행이 없습니다.";
            }
            var bits = issues.Select(i =>
            {
                string bit = (i.Poc ?? "") + " " + (i.Issues ?? i.Status ?? "");
                if (!string.IsNullOrWhiteSpace(i.Feedback))
                    bit += " / " + i.Feedback;
                return bit.Trim();
            });
            return (zh ? tag + " 问题: " : tag + " 이슈: ") + string.Join(" · ", bits);
        }

        private static string TagText(
            bool zh, string tag, bool cacheReady, string loadedDb, IGraphCache cache, JobRecord job)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return zh ? "请输入设备 Tag 或建设代码。" : "설비 Tag 또는 건설코드를 함께 적어 주세요.";
            }
            if (!cacheReady || cache == null || !cache.IsInitialized)
            {
                return zh
                    ? "载入 Cache 后才能查 " + tag + "。"
                    : "Cache를 올린 뒤에 " + tag + " 를 조회할 수 있습니다.";
            }

            NodeInfo node;
            if (cache.TryGetNodeByTag(tag, out node) && node != null)
                return FormatNode(zh, node, cache, job);

            IReadOnlyList<NodeInfo> byCode = cache.FindNodesByConstructionCode(tag, false);
            if (byCode != null && byCode.Count > 0)
                return FormatNode(zh, byCode[0], cache, job) + (byCode.Count > 1
                    ? (zh ? " 同建设代码 " + byCode.Count + " 台。" : " 같은 건설코드 설비 " + byCode.Count + "대.")
                    : "");

            IReadOnlyList<NodeInfo> partial = cache.FindNodesByTag(tag, true);
            if (partial != null && partial.Count == 1)
                return FormatNode(zh, partial[0], cache, job);
            if (partial != null && partial.Count > 1)
            {
                string names = string.Join(", ", partial.Take(8).Select(n => n.Tag).Where(t => !string.IsNullOrEmpty(t)));
                return zh
                    ? "相近 Tag " + partial.Count + " 台: " + names
                    : "비슷한 Tag " + partial.Count + "대: " + names;
            }

            return zh
                ? tag + " 在当前 Cache(" + loadedDb + ") 中未找到。"
                : tag + " 는 현재 Cache(" + loadedDb + ")에서 찾지 못했습니다.";
        }

        private static string FormatNode(bool zh, NodeInfo node, IGraphCache cache, JobRecord job)
        {
            int pocs = 0;
            if (cache != null)
            {
                IEnumerable<PocData> owned = cache.GetPocsByOwner(node.InstanceId);
                if (owned != null)
                    pocs = owned.Count();
            }
            string line = (node.Tag ?? "") + " · " + (node.Name ?? "")
                + " · " + (node.DivisionName ?? "")
                + " · POC " + pocs;
            if (!string.IsNullOrWhiteSpace(node.ConstructionCode))
                line += " · " + node.ConstructionCode;
            if (job != null && job.Summaries != null)
            {
                EquipmentTraceSummary summary = job.Summaries.FirstOrDefault(s =>
                    s != null && string.Equals(s.EquipmentTag, node.Tag, StringComparison.OrdinalIgnoreCase));
                if (summary != null)
                    line += zh ? " · 本次 " + summary.CheckResult : " · 이번 " + summary.CheckResult;
            }
            return zh ? "Cache 中有 " + line : "Cache에 있습니다. " + line;
        }

        private static string HistoryText(bool zh, string tag, IList<HistoryRow> historyRows)
        {
            if (historyRows == null || historyRows.Count == 0)
            {
                return zh
                    ? (string.IsNullOrEmpty(tag) ? "没有检查记录。" : tag + " 没有检查记录。")
                    : (string.IsNullOrEmpty(tag) ? "검수 기록이 없습니다." : tag + " 검수 기록이 없습니다.");
            }
            var bits = historyRows.Take(5).Select(r =>
                (r.At ?? "") + " · " + (r.UserName ?? "") + " · " + (r.Line ?? "") + " · " + (r.Target ?? ""));
            return (zh ? "最近记录: " : "최근 기록: ") + string.Join(" / ", bits);
        }

        private static string UnknownText(bool zh)
        {
            return zh
                ? "无法回答该问题。可问 Cache 状态、FAIL 设备、设备 Tag、保存位置。"
                : "이 질문은 답할 수 없습니다. Cache 상태, FAIL 설비, 설비 Tag, 저장 위치를 물어보세요.";
        }

        private static string Src(bool zh, string ko, string cn)
        {
            return zh ? cn : ko;
        }

        private static string JobSrc(bool zh, JobRecord job)
        {
            if (job == null)
                return Src(zh, "이번 Job 없음", "无本次作业");
            return Src(zh, "이번 Job 결과 · " + (job.Db ?? ""), "本次作业 · " + (job.Db ?? ""));
        }
    }
}
