using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FuzzySharp;
using FuzzySharp.PreProcess;
using PocTrace.Core.Engine;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Infrastructure;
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
            return Classify(text, null, null);
        }

        public static Match Classify(string text, string lastTag, IList<string> lastList)
        {
            var match = new Match { Intent = "unknown", Score = 0, How = "none" };
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
                return match;

            match.Tag = ExtractTag(raw);
            string norm = Normalize(raw);
            ApplyContext(norm, lastTag, lastList, match);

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

        private static void ApplyContext(string norm, string lastTag, IList<string> lastList, Match match)
        {
            if (match == null || !string.IsNullOrEmpty(match.Tag))
                return;
            int ordinal = OrdinalIndex(norm);
            if (ordinal >= 0 && lastList != null && ordinal < lastList.Count
                && !string.IsNullOrWhiteSpace(lastList[ordinal]))
            {
                match.Tag = lastList[ordinal].Trim();
                return;
            }
            if (!string.IsNullOrWhiteSpace(lastTag) && IsFollowUp(norm))
                match.Tag = lastTag.Trim();
        }

        private static int OrdinalIndex(string norm)
        {
            if (ContainsAny(norm, "첫번째", "첫 번째", "1번째", "1번", "第一个", "第一台"))
                return 0;
            if (ContainsAny(norm, "두번째", "두 번째", "2번째", "2번", "第二个", "第二台"))
                return 1;
            if (ContainsAny(norm, "세번째", "세 번째", "3번째", "3번", "第三个", "第三台"))
                return 2;
            return -1;
        }

        private static bool IsFollowUp(string norm)
        {
            return ContainsAny(norm,
                "그 설비", "그설비", "해당 설비", "해당설비", "그거", "이거", "이 설비", "이설비",
                "그 tag", "이 tag", "刚才", "那个设备", "这个设备", "该设备");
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
            if (ContainsAny(norm, "진행", "몇 퍼센트", "몇퍼센트", "작업 중", "작업중", "percent", "进度", "进行中"))
                return "progress";
            if (ContainsAny(norm, "미배치", "미설계", "未布置", "未设计"))
                return "unplaced";
            if (ContainsAny(norm, "몇 대", "몇대", "몇 개", "몇개", "몇 건", "몇건", "pass 수", "이슈 건", "多少台", "几台"))
                return "count";
            if (!string.IsNullOrEmpty(tag) && ContainsIssueWord(norm))
                return "issue";
            if (ContainsAny(norm, "fail", "실패", "불량", "이슈 설비", "문제 설비", "问题设备", "不合格"))
                return string.IsNullOrEmpty(tag) ? "fail" : "issue";
            if (!string.IsNullOrEmpty(tag) && ContainsAny(norm, "있", "찾", "조회", "tag", "설비", "건설", "있어", "있나", "cache", "캐시", "캐쉬", "缓存"))
                return "tag";
            if (ContainsAny(norm, "cache", "캐시", "캐쉬", "缓存", "로드됐", "올렸", "불러", "살아있", "메모리", "48시간", "만료", "오래"))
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
                "缓存状态", "cache 불러왔어", "메모리 line", "캐시 살아있어", "캐시 올라왔니",
                "48시간 지났어", "cache 만료"
            } },
            { "fail", new[] {
                "fail 설비 알려줘", "이슈 설비", "실패한 설비", "불량 설비",
                "问题设备", "不合格设备", "fail list"
            } },
            { "issue", new[] {
                "이 설비 이슈", "왜 fail이야", "문제 원인", "feedback 알려줘", "什么问题",
                "그 설비 이슈", "해당 설비 문제"
            } },
            { "tag", new[] {
                "이 설비 있어", "tag 조회", "건설코드 찾아줘", "设备在不在", "cache에 있나",
                "그 설비 조회"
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
            } },
            { "progress", new[] {
                "작업 진행", "몇 퍼센트야", "지금 뭐 하고 있어", "当前进度", "做到哪了"
            } },
            { "unplaced", new[] {
                "미배치 설비", "미설계 설비", "미배치 목록", "未布置设备", "未设计设备"
            } },
            { "count", new[] {
                "불량 몇 대야", "fail 몇 대", "pass 몇 대", "이슈 몇 건", "검수 몇 대",
                "多少台不合格", "问题几台"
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
            JobRecord runningJob,
            double cacheMaxAgeHours,
            string lastTag,
            IList<string> lastList,
            IList<HistoryRow> historyRows)
        {
            bool zh = string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase);
            Match match = Classify(text, lastTag, lastList);
            string intent = match.Intent ?? "unknown";
            string body;
            string source;
            List<string> contextList = new List<string>();

            if (intent == "help")
            {
                body = HelpText(zh);
                source = Src(zh, "도움말", "帮助");
            }
            else if (intent == "save")
            {
                body = SaveText(zh);
                source = Src(zh, "도움말 · 결과 저장", "帮助 · 保存结果");
            }
            else if (intent == "license")
            {
                body = LicenseText(zh, extraTools, isAdmin);
                source = Src(zh, "라이선스", "许可证");
            }
            else if (intent == "cache")
            {
                body = CacheText(zh, loadedDb, loadedSavedAt, cacheReady, cacheMaxAgeHours);
                source = Src(zh, "Line 상태", "Line 状态");
            }
            else if (intent == "history")
            {
                body = HistoryText(zh, match.Tag, historyRows);
                source = Src(zh, "검수 기록", "检查记录");
            }
            else if (intent == "progress")
            {
                body = ProgressText(zh, runningJob, job);
                source = runningJob != null
                    ? Src(zh, "진행 중 Job", "进行中作业")
                    : JobSrc(zh, job);
            }
            else if (intent == "unplaced")
            {
                body = PlacementText(zh, job, contextList);
                source = JobSrc(zh, job);
            }
            else if (intent == "count")
            {
                body = CountText(zh, job);
                source = JobSrc(zh, job);
            }
            else if (intent == "fail")
            {
                body = FailText(zh, job, contextList);
                source = JobSrc(zh, job);
            }
            else if (intent == "issue")
            {
                body = IssueText(zh, match.Tag, job);
                source = JobSrc(zh, job);
            }
            else if (intent == "tag")
            {
                body = TagText(zh, match.Tag, cacheReady, loadedDb, cache, job);
                source = cacheReady
                    ? Src(zh, "GraphCache · " + loadedDb, "GraphCache · " + loadedDb)
                    : Src(zh, "Cache 없음", "无 Cache");
            }
            else
            {
                intent = "unknown";
                body = UnknownText(zh);
                source = Src(zh, "규칙형 · 지원 질문만", "规则 · 仅支持的问题");
            }

            string contextTag = !string.IsNullOrEmpty(match.Tag) ? match.Tag : lastTag;
            return Reply(intent, match, body, source, Followups(zh, intent, contextTag, contextList), contextTag, contextList);
        }

        private static object Reply(
            string intent, Match match, string text, string source,
            IList<string> followups, string contextTag, IList<string> contextList)
        {
            return new
            {
                intent,
                tag = match == null ? null : match.Tag,
                score = match == null ? 0 : match.Score,
                how = match == null ? "none" : match.How,
                text,
                source,
                followups = followups ?? new List<string>(),
                contextTag,
                contextList = contextList ?? new List<string>()
            };
        }

        private static IList<string> Followups(bool zh, string intent, string tag, IList<string> contextList)
        {
            var list = new List<string>();
            if (intent == "tag" && !string.IsNullOrEmpty(tag))
            {
                list.Add(zh ? tag + " 问题" : tag + " 이슈");
                list.Add(zh ? tag + " 检查记录" : tag + " 검수 기록");
            }
            else if (intent == "fail" || intent == "unplaced" || intent == "count")
            {
                if (contextList != null && contextList.Count > 0)
                    list.Add(zh ? "第一个设备问题" : "첫 번째 설비 이슈");
                list.Add(zh ? "未布置设备" : "미배치 설비");
                list.Add(zh ? "不合格几台" : "불량 몇 대야");
            }
            else if (intent == "issue" && !string.IsNullOrEmpty(tag))
            {
                list.Add(zh ? tag + " 在不在" : tag + " 있어");
                list.Add(zh ? tag + " 检查记录" : tag + " 검수 기록");
            }
            else if (intent == "cache")
            {
                list.Add(zh ? "当前进度" : "작업 진행");
                list.Add(zh ? "保存位置" : "결과 어디에 저장돼");
            }
            else if (intent == "unknown" || intent == "help")
            {
                list.Add(zh ? "缓存状态" : "지금 cache 상태");
                list.Add(zh ? "问题设备" : "fail 설비 알려줘");
            }
            return list;
        }

        private static string HelpText(bool zh)
        {
            return zh
                ? "先选 Line，再点载入 Cache。然后输入 Tag 或建设代码做 Trace。对话可问 Cache 状态、进度、FAIL/未布置、数量、Tag 问题、保存位置。\n下一步: 先载入 Cache。"
                : "Line을 고른 뒤 Cache 불러오기를 누르고, Tag 또는 건설코드로 Trace합니다. 대화에서는 Cache 상태, 진행, FAIL·미배치, 수량, Tag 이슈, 저장 위치를 물을 수 있습니다.\n다음: Line을 고른 뒤 Cache 불러오기를 누르세요.";
        }

        private static string SaveText(bool zh)
        {
            return zh
                ? "结果保存到 D:\\HookupResult_{用户}_yyyyMMdd，每台设备一个 Excel，另有 Summary 1 个。\n下一步: 在结果画面点保存。"
                : "결과 저장은 D:\\HookupResult_{사용자}_yyyyMMdd 에 설비별 Excel과 Summary 1개를 남깁니다.\n다음: 결과 화면에서 결과 저장을 누르세요.";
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

        private static string CacheText(bool zh, string loadedDb, DateTime loadedSavedAt, bool cacheReady, double cacheMaxAgeHours)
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
            double age = loadedSavedAt == DateTime.MinValue
                ? -1
                : (DateTime.Now - loadedSavedAt).TotalHours;
            double limit = cacheMaxAgeHours > 0 ? cacheMaxAgeHours : CacheConstants.DefaultMaxAgeHours;
            string ageText = age < 0 ? "" : age.ToString("0.0", CultureInfo.InvariantCulture);
            bool expired = age > limit;
            if (zh)
            {
                return loadedDb + " Cache 已在内存中。DB sync " + when
                    + (ageText.Length == 0 ? "" : "，已过 " + ageText + " 小时")
                    + "，允许 " + limit.ToString("0", CultureInfo.InvariantCulture) + " 小时。"
                    + (expired ? "\n已超过允许时间。请让 Admin 更新 Cache。" : "\n下一步: 输入 Tag 或建设代码做 Trace。");
            }
            return loadedDb + " Cache가 메모리에 있습니다. DB sync " + when
                + (ageText.Length == 0 ? "" : ", 경과 " + ageText + "시간")
                + ", 허용 " + limit.ToString("0", CultureInfo.InvariantCulture) + "시간."
                + (expired ? "\n허용 시간을 넘었습니다. Admin에서 Cache를 갱신하세요." : "\n다음: Tag 또는 건설코드로 Trace하세요.");
        }

        private static string ProgressText(bool zh, JobRecord runningJob, JobRecord doneJob)
        {
            if (runningJob != null)
            {
                string item = string.IsNullOrWhiteSpace(runningJob.CurrentItem) ? "-" : runningJob.CurrentItem;
                return zh
                    ? "作业进行中: " + (runningJob.Kind ?? "") + " " + (runningJob.Db ?? "")
                        + " · " + runningJob.Percent + "% · " + runningJob.ItemsDone + "/" + runningJob.ItemsTotal
                        + " · 当前 " + item + "。"
                    : "작업 진행 중: " + (runningJob.Kind ?? "") + " " + (runningJob.Db ?? "")
                        + " · " + runningJob.Percent + "% · " + runningJob.ItemsDone + "/" + runningJob.ItemsTotal
                        + " · 현재 " + item + ".";
            }
            if (doneJob != null && doneJob.Summaries != null && doneJob.Summaries.Count > 0)
            {
                return zh
                    ? "没有进行中的作业。最近完成 " + doneJob.Summaries.Count + " 台。"
                    : "진행 중인 작업은 없습니다. 최근 완료 설비 " + doneJob.Summaries.Count + "대.";
            }
            return zh ? "没有进行中的作业。" : "진행 중인 작업은 없습니다.";
        }

        private static string CountText(bool zh, JobRecord job)
        {
            if (job == null || job.Summaries == null || job.Summaries.Count == 0)
            {
                return zh
                    ? "还没有本次 Trace 结果。请先完成 Pipe 检查。"
                    : "이번 Trace 결과가 없습니다. Pipe 검수를 먼저 끝내세요.";
            }
            int done = job.Summaries.Count;
            int fail = 0;
            int pass = 0;
            int unplaced = 0;
            int undesigned = 0;
            foreach (EquipmentTraceSummary row in job.Summaries)
            {
                if (row == null)
                    continue;
                if (IsUnplaced(row))
                    unplaced++;
                else if (IsUndesigned(row))
                    undesigned++;
                else if (IsFail(row))
                    fail++;
                else
                    pass++;
            }
            int issueRows = job.Issues == null ? 0 : job.Issues.Count;
            string cut = job.SummaryTruncated || job.IssuesTruncated
                ? (zh ? " 画面摘要可能被截断。" : " 화면 요약이 잘렸을 수 있습니다.")
                : "";
            return zh
                ? "本次 " + done + " 台: PASS " + pass + "，FAIL " + fail
                    + "，未布置 " + unplaced + "，未设计 " + undesigned
                    + "，问题行 " + issueRows + "。" + cut
                : "이번 설비 " + done + "대: PASS " + pass + ", FAIL " + fail
                    + ", 미배치 " + unplaced + ", 미설계 " + undesigned
                    + ", 이슈 행 " + issueRows + "." + cut;
        }

        private static string PlacementText(bool zh, JobRecord job, List<string> contextList)
        {
            if (job == null || job.Summaries == null || job.Summaries.Count == 0)
            {
                return zh
                    ? "还没有本次 Trace 结果。请先完成 Pipe 检查。"
                    : "이번 Trace 결과가 없습니다. Pipe 검수를 먼저 끝내세요.";
            }
            var rows = job.Summaries
                .Where(s => s != null && (IsUnplaced(s) || IsUndesigned(s)))
                .Take(12)
                .ToList();
            foreach (EquipmentTraceSummary row in rows)
            {
                if (!string.IsNullOrWhiteSpace(row.EquipmentTag))
                    contextList.Add(row.EquipmentTag);
            }
            if (rows.Count == 0)
                return zh ? "本次没有未布置或未设计设备。" : "이번 작업에 미배치·미설계 설비는 없습니다.";
            var bits = rows.Select(s =>
                (s.EquipmentTag ?? "") + " " + (s.Placement ?? s.CheckResult ?? ""));
            return (zh ? "未布置/未设计 " + rows.Count + " 台:\n" : "미배치·미설계 " + rows.Count + "대:\n")
                + string.Join("\n", bits);
        }

        private static string FailText(bool zh, JobRecord job, List<string> contextList)
        {
            if (job == null || job.Summaries == null || job.Summaries.Count == 0)
            {
                return zh
                    ? "还没有本次 Trace 结果。请先完成 Pipe 检查。"
                    : "이번 Trace 결과가 없습니다. Pipe 검수를 먼저 끝내세요.";
            }
            var fails = job.Summaries
                .Where(s => s != null && IsFail(s) && !IsUnplaced(s) && !IsUndesigned(s))
                .Take(12)
                .ToList();
            int done = job.Summaries.Count;
            int unplaced = job.Summaries.Count(s => s != null && IsUnplaced(s));
            int undesigned = job.Summaries.Count(s => s != null && IsUndesigned(s));
            foreach (EquipmentTraceSummary row in fails)
            {
                if (!string.IsNullOrWhiteSpace(row.EquipmentTag))
                    contextList.Add(row.EquipmentTag);
            }
            if (fails.Count == 0)
            {
                return zh
                    ? "本次作业 " + done + " 台，没有 FAIL 设备。未布置 " + unplaced + "，未设计 " + undesigned + "。"
                    : "이번 작업 설비 " + done + "대이며 FAIL 설비는 없습니다. 미배치 " + unplaced + ", 미설계 " + undesigned + ".";
            }
            var bits = fails.Select(s =>
                (s.EquipmentTag ?? "")
                + " ERR " + s.CountERR
                + " · " + s.TotalLength.ToString("0.0", CultureInfo.InvariantCulture) + "m"
                + (string.IsNullOrWhiteSpace(s.CheckResult) ? "" : " · " + s.CheckResult));
            return (zh
                    ? "本次 " + done + " 台，问题设备 " + fails.Count + " 台。未布置 " + unplaced + "，未设计 " + undesigned + "。\n"
                    : "이번 작업 설비 " + done + "대 중 이슈 설비 " + fails.Count + "대. 미배치 " + unplaced + ", 미설계 " + undesigned + ".\n")
                + string.Join("\n", bits)
                + (zh ? "\n下一步: 输入设备 Tag 查看问题。" : "\n다음: 설비 Tag를 적어 이슈를 물으세요.");
        }

        private static string IssueText(bool zh, string tag, JobRecord job)
        {
            if (string.IsNullOrEmpty(tag))
                return FailText(zh, job, new List<string>());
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
            string head = tag + " · " + (string.IsNullOrEmpty(result) ? "PASS" : result);
            if (summary != null)
            {
                head += " · ERR " + summary.CountERR
                    + " · POC " + summary.TotalPocCount
                    + " · " + summary.TotalLength.ToString("0.0", CultureInfo.InvariantCulture) + "m";
                if (!string.IsNullOrWhiteSpace(summary.EquipmentName))
                    head += " · " + summary.EquipmentName;
                if (summary.Names != null && summary.Names.Count > 0
                    && !string.IsNullOrWhiteSpace(summary.Names[0].Subdivision1))
                    head += " · " + summary.Names[0].Subdivision1;
            }
            if (issues.Count == 0)
            {
                return zh
                    ? head + "，没有问题行。"
                    : head + "이며 이슈 행이 없습니다.";
            }
            var bits = issues.Select(i =>
            {
                string bit = "- " + (i.Poc ?? "") + " · " + (i.Status ?? "") + " · " + (i.Issues ?? "");
                if (!string.IsNullOrWhiteSpace(i.Feedback))
                    bit += "\n  Feedback: " + i.Feedback;
                return bit.Trim();
            });
            return head + "\n" + string.Join("\n", bits);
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
            if (!string.IsNullOrWhiteSpace(node.Sub1Name))
                line += " · " + node.Sub1Name;
            if (!string.IsNullOrWhiteSpace(node.Sub2Name))
                line += " · " + node.Sub2Name;
            if (!string.IsNullOrWhiteSpace(node.ConstructionCode))
                line += " · " + node.ConstructionCode;
            if (!string.IsNullOrWhiteSpace(node.BimId))
                line += " · BIM " + node.BimId;
            if (!string.IsNullOrWhiteSpace(node.BimGroupName))
                line += " · " + node.BimGroupName;
            if (job != null && job.Summaries != null)
            {
                EquipmentTraceSummary summary = job.Summaries.FirstOrDefault(s =>
                    s != null && string.Equals(s.EquipmentTag, node.Tag, StringComparison.OrdinalIgnoreCase));
                if (summary != null)
                {
                    line += zh ? " · 本次 " + summary.CheckResult : " · 이번 " + summary.CheckResult;
                    line += " · ERR " + summary.CountERR;
                }
            }
            string next = zh
                ? "\n下一步: 可问该设备问题或检查记录。"
                : "\n다음: 그 설비 이슈 또는 검수 기록을 물을 수 있습니다.";
            return (zh ? "Cache 中有 " + line : "Cache에 있습니다. " + line) + next;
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
                (r.At ?? "") + " · " + (r.UserName ?? "") + " · " + (r.Method ?? "")
                + " · " + (r.Line ?? "") + " · " + (r.Target ?? "")
                + (string.IsNullOrWhiteSpace(r.ConstructionCode) ? "" : " · " + r.ConstructionCode));
            return (zh ? "最近记录:\n" : "최근 기록:\n") + string.Join("\n", bits);
        }

        private static string UnknownText(bool zh)
        {
            return zh
                ? "无法回答该问题。可问 Cache 状态、进度、FAIL/未布置、数量、设备 Tag、保存位置。"
                : "이 질문은 답할 수 없습니다. Cache 상태, 진행, FAIL·미배치, 수량, 설비 Tag, 저장 위치를 물어보세요.";
        }

        private static bool IsFail(EquipmentTraceSummary row)
        {
            return row != null && (row.CountERR > 0
                || string.Equals(row.CheckResult, "FAIL", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsUnplaced(EquipmentTraceSummary row)
        {
            return row != null && (string.Equals(row.Placement, BatchPlacement.Unplaced, StringComparison.Ordinal)
                || string.Equals(row.CheckResult, BatchPlacement.Unplaced, StringComparison.Ordinal));
        }

        private static bool IsUndesigned(EquipmentTraceSummary row)
        {
            return row != null && (string.Equals(row.Placement, BatchPlacement.Undesigned, StringComparison.Ordinal)
                || string.Equals(row.CheckResult, BatchPlacement.Undesigned, StringComparison.Ordinal));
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
