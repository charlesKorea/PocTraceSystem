using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JLic;
using PocTrace.Core.Composition;
using PocTrace.Core.Engine;
using PocTrace.Core.Engine.Reporting;
using PocTrace.Core.Engine.SpareNozzle;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Data;
using PocTrace.Core.Licensing;
using PocTrace.Core.Models;
using PocTrace.Core.Models.ReverseTrace;
using PocTrace.Demolition;
using PocTrace.Demolition.Export;
using PocTrace.Demolition.Input;
using PocTrace.Demolition.Jobs;
using PocTrace.NozzleTrace.Input;
using PocTrace.NozzleTrace.Jobs;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using Serilog;

namespace PocTrace.Web
{
    /// <summary>
    /// Viewer MainViewModel의 로드 / 단건 Trace / 배치 / Excel을 HTTP 작업으로 옮긴 것.
    /// Cache 파일은 읽기만 하고, Excel은 사용자 PC의 LocalAppData에 둔다.
    /// </summary>
    internal sealed class PortalService
    {
        public const int MaxBatchTags = 300;
        public const int MaxDemolitionRows = 2000;
        public const int MaxSummaryRows = 500;
        public const int MaxIssueRows = 200;

        private readonly PocTraceAppServices _services;
        private readonly LicenseResult _license;
        private readonly object _gate = new object();
        private readonly Dictionary<string, JobRecord> _jobs = new Dictionary<string, JobRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DemolitionDraft> _drafts = new Dictionary<string, DemolitionDraft>(StringComparer.OrdinalIgnoreCase);

        private string _loadedDb;
        private DateTime _loadedSavedAt;

        public PortalService(PocTraceAppServices services, LicenseResult license)
        {
            _services = services;
            _license = license ?? LicenseResult.Fail(LicenseErrorCode.FileMissing, "라이선스가 없습니다.");
            Directory.CreateDirectory(WorkRoot);
        }

        public bool HasLicense
        {
            get { return _license != null && _license.Success; }
        }

        public bool HasRunningJob
        {
            get
            {
                lock (_gate)
                    return _jobs.Values.Any(j => j.State == "running");
            }
        }

        public bool IsAdmin
        {
            get { return _license != null && _license.Success && _license.HasGroup("Admin"); }
        }

        public bool CanUseExtraTools
        {
            get { return PocTraceLicense.CanUseExtraTools(_license); }
        }

        public object GetLicenseView()
        {
            return PocTraceLicense.ClientView(_license);
        }

        public object GetPrefs()
        {
            return WebLocalStore.ReadPrefs();
        }

        public void SavePrefs(string lang, string theme)
        {
            WebLocalStore.WritePrefs(lang, theme);
        }

        public object GetHistory(HistoryQuery query)
        {
            string user = CurrentUser();
            HistoryResult result = InspectionHistory.Query(query, user);
            return new
            {
                userName = user,
                shared = new
                {
                    available = result.SharedAvailable,
                    error = SharedFolderError(result.SharedError)
                },
                canDelete = IsAdmin,
                truncated = result.Truncated,
                maxRows = SharedHistoryStore.MaxRows,
                users = result.Users,
                methods = result.Methods,
                lines = result.Lines,
                rows = result.Rows.Select(r => new
                {
                    at = r.At,
                    userName = r.UserName,
                    method = r.Method,
                    line = r.Line,
                    target = r.Target,
                    constructionCode = r.ConstructionCode
                }).ToList()
            };
        }

        public int DeleteHistory(IList<HistoryKey> items)
        {
            if (!IsAdmin)
                throw new PortalForbiddenException(Msg("Admin 권한이 있어야 기록을 지울 수 있습니다.", "只有 Admin 权限可以删除记录。"));
            if (items == null || items.Count == 0)
                throw new PortalInputException(Msg("지울 행을 선택하세요.", "请选择要删除的行。"));
            if (items.Count > SharedHistoryStore.MaxRows)
                throw new PortalInputException(Msg("한 번에 지울 수 있는 행 수를 넘었습니다.", "超过一次可删除的行数。"));

            string error;
            if (!SharedHistoryStore.IsAvailable(out error))
                throw new PortalInputException(Msg(
                    "공용 기록 폴더에 연결할 수 없어 지우지 않았습니다. 연결을 확인한 뒤 다시 시도하세요.",
                    "无法连接公用记录文件夹，未删除任何内容。请检查连接后重试。"));

            string user = CurrentUser();
            try
            {
                int count = InspectionHistory.Delete(items, user, user);
                Log.Information("[Web] 검수 기록 {Count}행 삭제 by {User}", count, user);
                return count;
            }
            catch (IOException ex)
            {
                Log.Warning(ex, "[Web] 검수 기록 삭제 실패");
                throw new PortalInputException(Msg(
                    "공용 기록 폴더에 쓰지 못해 지우지 않았습니다. 잠시 뒤 다시 시도하세요.",
                    "无法写入公用记录文件夹，未删除任何内容。请稍后重试。"));
            }
        }

        public byte[] BuildHistoryExcel(HistoryQuery query, bool zh)
        {
            HistoryResult result = InspectionHistory.Query(query, CurrentUser());
            return WebExcel.BuildHistory(result.Rows, zh, method => MethodTitle(method, zh));
        }

        private static string MethodTitle(string method, bool zh)
        {
            switch ((method ?? "").ToLowerInvariant())
            {
                case "trace": return zh ? "Pipe Trace" : "배관 Trace";
                case "batch": return zh ? "Batch Trace" : "배치 Trace";
                case "demolition": return zh ? "拆除检验" : "철거검수";
                case "nozzle": return zh ? "Nozzle Trace" : "노즐추적";
                default: return method ?? "";
            }
        }

        public string CurrentUser()
        {
            return _license == null ? "" : (_license.UserName ?? "");
        }

        private void RememberInspection(
            string method,
            string line,
            IEnumerable<string> targets,
            IDictionary<string, string> constructionCodes = null)
        {
            if (IsAdmin)
                return;
            try
            {
                InspectionHistory.Record(CurrentUser(), method, line, targets, constructionCodes);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[Web] inspection history");
            }
        }

        private static Dictionary<string, string> InspectionConstructionCodes(
            IEnumerable<TraceResult> results,
            IEnumerable<EqCodeSheet.BatchUploadRow> uploadRows = null)
        {
            var codes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (results != null)
            {
                foreach (TraceResult result in results)
                {
                    if (result == null ||
                        string.IsNullOrWhiteSpace(result.StartEquipmentTag) ||
                        string.IsNullOrWhiteSpace(result.ConstructionCode))
                        continue;
                    string tag = result.StartEquipmentTag.Trim();
                    if (!codes.ContainsKey(tag))
                        codes[tag] = result.ConstructionCode.Trim();
                }
            }
            if (uploadRows != null)
            {
                foreach (EqCodeSheet.BatchUploadRow row in uploadRows)
                {
                    if (row == null ||
                        string.IsNullOrWhiteSpace(row.EqCode) ||
                        string.IsNullOrWhiteSpace(row.ConstructionCode))
                        continue;
                    codes[row.EqCode.Trim()] = row.ConstructionCode.Trim();
                }
            }
            return codes;
        }

        public object PreviewBatchUpload(byte[] bytes, string fileName)
        {
            if (bytes == null || bytes.Length == 0)
                throw new PortalInputException(Msg("파일이 비어 있습니다.", "文件为空。"));

            string ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".xlsm")
                throw new PortalInputException(Msg(
                    "Excel 파일만 올릴 수 있습니다. (xlsx, xlsm)",
                    "只能上传 Excel 文件。(xlsx, xlsm)"));

            EqCodeSheet.ReadResult read;
            try
            {
                read = EqCodeSheet.Read(bytes);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[Web] batch excel");
                throw new PortalInputException(Msg(
                    "Excel 파일을 읽지 못했습니다. 암호가 걸려 있거나 손상된 파일일 수 있습니다.",
                    "无法读取 Excel 文件。文件可能有密码或已损坏。"));
            }

            if (!read.HeaderFound)
                throw new PortalInputException(Msg(
                    "첫 행에 eq code 헤더가 없습니다. 그 열을 설비 Tag로 읽습니다.",
                    "首行没有 eq code 表头。该列会当作设备 Tag。"));
            if (read.Values.Count == 0)
                throw new PortalInputException(Msg(
                    "eq code 열에 Tag가 없습니다.",
                    "eq code 列没有 Tag。"));

            return new
            {
                fileName = Path.GetFileName(fileName ?? ""),
                sheet = read.SheetName,
                count = read.Values.Count,
                nonBlank = read.NonBlank,
                duplicates = read.Duplicates,
                max = MaxBatchTags,
                text = string.Join("\n", read.Values),
                rows = read.Rows.Select(r => new
                {
                    eqCode = r.EqCode,
                    major = r.Major,
                    minor = r.Minor,
                    constructionCode = r.ConstructionCode,
                    designer = r.Designer,
                    moveInDate = r.MoveInDate,
                    drawingNeedDate = r.DrawingNeedDate,
                    constructionPresent = r.ConstructionPresent
                }).ToList()
            };
        }

        public static string WorkRoot =>
            PocTraceLocalPaths.AppDirectory(PocTraceLocalPaths.Web);

        public object GetLines()
        {
            var gate = CacheFreshnessGuard.EvaluateViewerStartup();
            var lines = new List<object>();
            double factor = MemoryFactor();
            foreach (string db in GlobalConfig.TargetDatabases)
            {
                DateTime savedAt;
                int version;
                string source;
                bool found = CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source);
                double age = found ? (DateTime.Now - savedAt).TotalHours : -1;
                double cacheMb = found ? Math.Round(SystemMemory.CacheFolderMb(GlobalConfig.GetLiveCacheDirectory(db)), 0) : 0;
                lines.Add(new
                {
                    db,
                    found,
                    savedAt = found ? savedAt.ToString("yyyy-MM-dd HH:mm") : null,
                    syncDate = found ? savedAt.ToString("yyyy-MM-dd") : null,
                    cacheMb = cacheMb,
                    estimateMb = SystemMemory.EstimateMb(cacheMb, factor),
                    ageHours = found ? Math.Round(age, 1) : (double?)null,
                    version = found ? version : (int?)null,
                    allowed = found && age <= GlobalConfig.CacheMaxAgeHours,
                    loaded = string.Equals(_loadedDb, db, StringComparison.OrdinalIgnoreCase)
                });
            }

            return new
            {
                allowed = gate.Allowed,
                message = gate.Message,
                sharedCachePath = GlobalConfig.SharedCachePath,
                dailyReportPath = GlobalConfig.DailyReportPath,
                cacheMaxAgeHours = GlobalConfig.CacheMaxAgeHours,
                loadedDb = _loadedDb,
                memory = MemoryView(factor),
                lines,
                details = gate.Details,
                limits = new
                {
                    maxBatchTags = MaxBatchTags,
                    maxNozzleKeys = MaxBatchTags,
                    maxDemolitionRows = MaxDemolitionRows,
                    maxSummaryRows = MaxSummaryRows,
                    maxIssueRows = MaxIssueRows
                }
            };
        }

        private static double MemoryFactor()
        {
            double parsed;
            string raw = System.Configuration.ConfigurationManager.AppSettings["MemoryEstimateFactor"];
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed)
                && parsed >= 0.5 && parsed <= 20)
                return parsed;
            return 3.0;
        }

        private static object MemoryView(double factor)
        {
            double total;
            double available;
            bool ok = SystemMemory.TryReadPhysical(out total, out available);
            return new
            {
                known = ok,
                totalMb = ok ? Math.Round(total, 0) : 0,
                availableMb = ok ? Math.Round(available, 0) : 0,
                processMb = Math.Round(SystemMemory.ProcessPrivateMb(), 0),
                factor
            };
        }

        public string StartCacheLoad(string db)
        {
            db = RequireDb(db);
            DateTime savedAt;
            int version;
            string source;
            bool fresh = CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source);
            bool ready = fresh
                && string.Equals(_loadedDb, db, StringComparison.OrdinalIgnoreCase)
                && _loadedSavedAt == savedAt
                && _services.CacheManager.IsInitialized;
            JobRecord job = BeginJob("load", db, db);
            if (ready)
            {
                lock (_gate)
                {
                    job.State = "done";
                    job.Percent = 100;
                    job.Message = Msg(
                        db + " Cache가 이미 메모리에 있습니다. Tag를 입력하세요.",
                        db + " Cache已在内存中。请输入 Tag。");
                }
                return job.Id;
            }

            Task.Run(() => RunCacheLoad(job));
            return job.Id;
        }

        public string StartTrace(string db, string tag, bool writeHtml, bool writePipe, bool writeBom = true)
        {
            return StartTrace(db, tag, writeHtml, writePipe, writeBom, "tag");
        }

        public string StartTrace(
            string db, string tag, bool writeHtml, bool writePipe, bool writeBom, string lookupKind)
        {
            db = RequireDb(db);
            tag = (tag ?? "").Trim();
            if (tag.Length == 0)
                throw new PortalInputException(Msg("EQPID 또는 건설코드를 입력하세요.", "请输入 EQPID 或建设代码。"));
            if (tag.Length > 200)
                throw new PortalInputException(Msg("키가 너무 깁니다.", "关键字过长。"));

            bool byCode = IsConstructionLookup(lookupKind);
            JobRecord job = BeginJob("trace", db, (byCode ? "code:" : "tag:") + tag);
            job.WriteHtml = writeHtml;
            job.WritePipe = writePipe;
            job.WriteBom = writeBom;
            job.ByConstructionCode = byCode;
            Task.Run(() => RunSingle(job, tag));
            return job.Id;
        }

        public string StartBatch(string db, string text, bool writeHtml, bool writePipe, JToken rows = null, bool writeBom = true)
        {
            return StartBatch(db, text, writeHtml, writePipe, rows, writeBom, "tag");
        }

        public string StartBatch(
            string db, string text, bool writeHtml, bool writePipe, JToken rows, bool writeBom, string lookupKind)
        {
            db = RequireDb(db);
            var tags = SplitTags(text);
            if (tags.Count == 0)
                throw new PortalInputException(Msg("배치 키를 입력하세요.", "请输入批量关键字。"));
            if (tags.Count > MaxBatchTags)
                throw new PortalInputException(Msg(
                    "배치는 한 번에 " + MaxBatchTags + "개까지입니다. 지금은 " + tags.Count + "개입니다.",
                    "批量一次最多 " + MaxBatchTags + " 个。当前 " + tags.Count + " 个。"));

            bool byCode = IsConstructionLookup(lookupKind);
            JobRecord job = BeginJob("batch", db, tags.Count + (byCode ? " codes" : " tags"));
            job.WriteHtml = writeHtml;
            job.WritePipe = writePipe;
            job.WriteBom = writeBom;
            job.ByConstructionCode = byCode;
            job.UploadRows = ReadUploadRows(rows);
            Task.Run(() => RunBatch(job, tags));
            return job.Id;
        }

        private static bool IsConstructionLookup(string lookupKind)
        {
            if (string.IsNullOrWhiteSpace(lookupKind))
                return false;
            string k = lookupKind.Trim();
            return string.Equals(k, "construction", StringComparison.OrdinalIgnoreCase)
                || string.Equals(k, "constructioncode", StringComparison.OrdinalIgnoreCase)
                || string.Equals(k, "code", StringComparison.OrdinalIgnoreCase);
        }

        private static List<EqCodeSheet.BatchUploadRow> ReadUploadRows(JToken token)
        {
            var list = new List<EqCodeSheet.BatchUploadRow>();
            var arr = token as JArray;
            if (arr == null)
                return list;
            foreach (var item in arr)
            {
                var row = item as JObject;
                if (row == null)
                    continue;
                string eq = TokenText(row, "eqCode");
                if (eq.Length == 0)
                    continue;
                list.Add(new EqCodeSheet.BatchUploadRow
                {
                    EqCode = eq,
                    Major = TokenText(row, "major"),
                    Minor = TokenText(row, "minor"),
                    ConstructionCode = TokenText(row, "constructionCode"),
                    Designer = TokenText(row, "designer"),
                    MoveInDate = TokenText(row, "moveInDate"),
                    DrawingNeedDate = TokenText(row, "drawingNeedDate"),
                    ConstructionPresent = TokenFlag(row, "constructionPresent")
                });
            }
            return list;
        }

        private static string TokenText(JObject row, string name)
        {
            var token = row[name];
            if (token == null || token.Type == JTokenType.Null)
                return "";
            return (token.ToString() ?? "").Trim();
        }

        private static bool TokenFlag(JObject row, string name)
        {
            var token = row[name];
            if (token == null || token.Type == JTokenType.Null)
                return false;
            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();
            return string.Equals(token.ToString(), "true", StringComparison.OrdinalIgnoreCase);
        }

        public JobRecord FindJob(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;
            lock (_gate)
            {
                JobRecord job;
                return _jobs.TryGetValue(id.Trim(), out job) ? job : null;
            }
        }

        private void RunSingle(JobRecord job, string tag)
        {
            try
            {
                var token = TokenOf(job);
                EnsureLoaded(job.Db, job, 0, 50);
                token.ThrowIfCancellationRequested();
                SetPhase(job, "trace", 50, 86, Msg("Trace 중: ", "Trace 中: ") + tag);

                var engine = _services.CreateTraceEngine();
                var results = engine.RunTrace(
                        tag, 0, GlobalConfig.EnableDetailedDebug, token,
                        includePartialTagMatch: true,
                        byConstructionCode: job.ByConstructionCode)
                    ?? new List<TraceResult>();

                token.ThrowIfCancellationRequested();
                SetPhase(job, "excel", 88, 98, Msg("Excel 저장 중", "正在保存 Excel"));
                var summaries = EquipmentSummaryBuilder.Build(results);
                var issues = new List<TraceIssueView>();
                bool truncated = false;
                AppendIssues(results, issues, ref truncated);
                string jobDir = JobDirectory(job);
                string path = Path.Combine(jobDir, TraceExcelFileName(job.Db, tag));
                _services.ExcelReport.SaveSingleFileReport(
                    path, results, _services.CacheManager, job.WriteHtml, null, job.WritePipe, job.WriteBom,
                    writeDrawingSheet: false);
                bool singleExcelReady = File.Exists(path);
                for (int i = 0; i < summaries.Count; i++)
                {
                    if (singleExcelReady && summaries[i] != null && KeepsEquipExcel(summaries[i]))
                        summaries[i].ExcelFilePath = path;
                }

                lock (_gate)
                {
                    job.Summaries = summaries;
                    job.DetailResults = results;
                    job.Issues = issues;
                    job.IssuesTruncated = truncated;
                    if (truncated)
                        job.Warnings.Add(IssueCapWarning());
                    job.ExcelPath = path;
                    job.OutputDirectory = jobDir;
                    if (job.WriteHtml)
                        job.HtmlPath = Path.ChangeExtension(path, ".html");
                    job.ResultCount = results.Count;
                    job.Percent = 100;
                    job.State = "done";
                    bool noResult = summaries.Count == 0 && results.Count == 0;
                    job.Message = Msg(
                        "완료. 설비 " + summaries.Count + "건, 결과 " + results.Count + "행"
                            + (noResult ? "\n혹시 건설코드에 delete 표기가 있는 설비 아닌가요?" : ""),
                        "完成。设备 " + summaries.Count + " 台，结果 " + results.Count + " 行"
                            + (noResult ? "\n请确认该设备的建设代码中是否标有 delete。" : ""));
                }
                Dictionary<string, string> singleCodes = InspectionConstructionCodes(results);
                if (!singleCodes.ContainsKey(tag) && singleCodes.Count > 0)
                    singleCodes[tag] = singleCodes.Values.First();
                RememberInspection(
                    "trace",
                    job.Db,
                    new[] { tag },
                    singleCodes);
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                MarkCancelled(job);
            }
            catch (Exception ex)
            {
                Fail(job, ex);
            }
        }

        private void RunBatch(JobRecord job, List<string> tags)
        {
            string outputDir = null;
            var summaries = new List<EquipmentTraceSummary>();
            var allDetails = new List<TraceResult>();
            var sketchRows = job.WriteHtml ? new List<TraceResult>() : null;
            var historyCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var issues = new List<TraceIssueView>();
            bool truncated = false;
            int savedFiles = 0;
            try
            {
                var token = TokenOf(job);
                EnsureLoaded(job.Db, job, 0, 20);
                outputDir = JobDirectory(job);
                int done = 0;
                lock (_gate)
                {
                    job.ItemsTotal = tags.Count;
                }

                foreach (string tag in tags)
                {
                    token.ThrowIfCancellationRequested();
                    int from = 20 + (int)(72.0 * done / tags.Count);
                    int to = 20 + (int)(72.0 * (done + 1) / tags.Count);
                    SetPhase(job, "trace", from, to - 1,
                        Msg("Trace ", "Trace ") + (done + 1) + "/" + tags.Count + " " + tag);
                    lock (_gate)
                    {
                        job.ItemsDone = done;
                        job.CurrentItem = tag;
                    }
                    try
                    {
                        var engine = _services.CreateTraceEngine();
                        var results = engine.RunBatchTag(
                            tag, GlobalConfig.EnableDetailedDebug, token, job.ByConstructionCode);
                        if (results == null || results.Count == 0)
                        {
                            Log.Warning("[WebBatch] 결과 없음: {Tag}", tag);
                            job.Warnings.Add(tag + ": " + Msg("결과가 없어 개별 파일을 만들지 않았습니다.", "没有结果，未生成单独文件。"));
                        }
                        else
                        {
                            AppendIssues(results, issues, ref truncated);
                            foreach (KeyValuePair<string, string> pair in InspectionConstructionCodes(results))
                            {
                                if (!historyCodes.ContainsKey(pair.Key))
                                    historyCodes[pair.Key] = pair.Value;
                            }
                            var part = EquipmentSummaryBuilder.Build(results);
                            summaries.AddRange(part);
                            allDetails.AddRange(results);
                            if (sketchRows != null)
                                sketchRows.AddRange(results);
                            if (BatchPlacement.KeepsIndividualExcel(results))
                            {
                                // 설비 Tag별로 개별 엑셀을 만든다(한 키에 설비가 여러 개여도 Tag마다 분리).
                                savedFiles += SaveEquipExcelFiles(
                                    job, outputDir, part, results, writeHtmlBeside: job.WriteHtml);
                            }
                        }
                    }
                    catch (Exception ex) when (IsCancelled(ex))
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "[WebBatch] {Tag}", tag);
                        job.Warnings.Add(tag + ": " + ex.Message);
                    }

                    done++;
                    lock (_gate)
                    {
                        job.ItemsDone = done;
                    }
                }

                token.ThrowIfCancellationRequested();
                string summaryPath = null;
                var keepSummaries = summaries.Where(KeepsEquipExcel).ToList();
                if (keepSummaries.Count > 1)
                {
                    SetPhase(job, "summary", 93, 98, Msg("요약 Excel 저장 중", "正在保存汇总 Excel"));
                    summaryPath = Path.Combine(outputDir, "Summary.xlsx");
                    _services.ExcelReport.SaveBatchSummaryReport(
                        summaryPath, summaries, job.Db, job.WriteHtml, sketchRows, _services.CacheManager, job.UploadRows,
                        writeDrawingSheet: false);
                    if (job.WriteHtml)
                        job.HtmlPath = Path.ChangeExtension(summaryPath, ".html");
                }
                else if (job.WriteHtml && keepSummaries.Count == 1 && sketchRows != null && sketchRows.Count > 0)
                {
                    // 1대: Summary.xlsx 없이 HTML Drawing만 남긴다.
                    SetPhase(job, "summary", 93, 98, Msg("HTML Drawing 저장 중", "正在保存 HTML Drawing"));
                    summaryPath = Path.Combine(outputDir, "Summary.html");
                    var ordered = summaries
                        .Where(s => s == null || !string.Equals(s.Placement, BatchPlacement.Undesigned, StringComparison.Ordinal))
                        .OrderBy(x => x.EquipmentTag)
                        .ToList();
                    TraceSketch.WriteHtml(
                        summaryPath,
                        ordered,
                        job.Db,
                        sketchRows,
                        _services.CacheManager,
                        DdwLine.IsCacheKey(job.Db));
                    job.HtmlPath = summaryPath;
                }

                lock (_gate)
                {
                    job.Summaries = summaries.OrderBy(s => s.EquipmentTag).ToList();
                    job.DetailResults = allDetails;
                    job.Issues = issues;
                    job.IssuesTruncated = truncated;
                    if (truncated)
                        job.Warnings.Add(IssueCapWarning());
                    job.ExcelPath = summaryPath;
                    job.ZipPath = null;
                    job.OutputDirectory = outputDir;
                    job.ResultCount = summaries.Count;
                    job.Percent = 100;
                    job.State = "done";
                    job.Message = Msg(
                        "배치 완료. 개별 파일 " + savedFiles + "개 + Summary 1개",
                        "批量完成。单独文件 " + savedFiles + " 个 + Summary 1 个");
                }
                foreach (KeyValuePair<string, string> pair in InspectionConstructionCodes(null, job.UploadRows))
                    historyCodes[pair.Key] = pair.Value;
                RememberInspection(
                    "batch",
                    job.Db,
                    tags,
                    historyCodes);
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                lock (_gate)
                {
                    job.Summaries = summaries.OrderBy(s => s.EquipmentTag).ToList();
                    job.DetailResults = allDetails;
                    job.Issues = issues;
                    job.IssuesTruncated = truncated;
                    job.OutputDirectory = outputDir;
                    job.ResultCount = summaries.Count;
                    job.State = "cancelled";
                    job.Error = null;
                    job.Message = Msg("작업을 취소했습니다.", "已取消作业。");
                }
            }
            catch (Exception ex)
            {
                Fail(job, ex);
            }
        }

        private void EnsureLoaded(string db, JobRecord job, int lo = 0, int hi = 100)
        {
            string block = FreshnessBlock(db);
            if (block != null)
                throw new InvalidOperationException(block);

            DateTime savedAt;
            int version;
            string source;
            if (!CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source))
                throw new InvalidOperationException(Msg("Cache 시각을 읽지 못했습니다: ", "无法读取Cache时间: ") + db);

            bool same = string.Equals(_loadedDb, db, StringComparison.OrdinalIgnoreCase)
                && _services.CacheManager.IsInitialized
                && _loadedSavedAt == savedAt;
            if (same)
                return;

            SetStage(job, CacheLoadStages.Open, lo, hi);
            var progress = new Progress<string>(msg =>
            {
                CacheLoadStages.Stage stage = CacheLoadStages.Match(msg);
                if (stage != null)
                    SetStage(job, stage, lo, hi);
            });
            var loaded = _services.GraphLoader.LoadGraphDataAsync(db, progress).GetAwaiter().GetResult();
            if (loaded.Nodes == null)
                throw new InvalidOperationException(Msg(
                    db + " Cache를 읽지 못했습니다. Admin Cache 갱신 여부를 확인하세요.",
                    "未能读取 " + db + " Cache。请确认 Admin 是否已更新Cache。"));

            SetStage(job, CacheLoadStages.UtMapping, lo, hi);
            var utMaps = _services.GraphLoader.LoadUtMapping();
            var nodes = loaded.Nodes;
            var pocs = loaded.Pocs;
            var pipes = loaded.Pipes;
            var takeoffs = loaded.Takeoffs;
            var dyn = loaded.HookupNumbers;
            var spaces = loaded.Spaces;
            var utCompat = loaded.UtilityCompatible;
            loaded = default;
            _services.CacheManager.Initialize(
                db, nodes, pocs, pipes, takeoffs, dyn, utMaps, buildReverseGraphIndex: false, progress: progress);
            _services.CacheManager.SetSpaces(spaces);
            _services.CacheManager.SetUtilityCompatible(utCompat);
            nodes = null;
            pocs = null;
            pipes = null;
            takeoffs = null;
            dyn = null;
            spaces = null;
            utCompat = null;
            _services.CacheManager.BuildReverseIndexAfterInputsReleased(progress);

            _loadedDb = db;
            _loadedSavedAt = savedAt;
            Log.Information("[Web] cache loaded {Db} savedAt={SavedAt:yyyy-MM-dd HH:mm} v{Version}", db, savedAt, version);
        }

        private void SetPhase(JobRecord job, string stage, int percent, int creepTo, string message)
        {
            lock (_gate)
            {
                job.Stage = stage;
                job.Percent = Math.Max(job.Percent, Math.Min(99, percent));
                job.CreepTo = Math.Min(99, Math.Max(job.Percent, creepTo));
                job.Message = message;
            }
        }

        private void SetStage(JobRecord job, CacheLoadStages.Stage stage, int lo, int hi)
        {
            int percent = CacheLoadStages.Scale(stage.Percent, lo, hi);
            lock (_gate)
            {
                if (percent < job.Percent && job.Stage != null && job.Stage.StartsWith("cache:", StringComparison.Ordinal))
                    percent = job.Percent;
                job.Percent = Math.Max(1, Math.Min(99, percent));
                job.Stage = "cache:" + stage.Key;
                job.CreepTo = Math.Min(99, job.Percent + Math.Max(2, (hi - lo) / 12));
                job.Message = Msg(stage.Ko, stage.Zh);
            }
        }

        private void RunCacheLoad(JobRecord job)
        {
            try
            {
                EnsureLoaded(job.Db, job);
                TokenOf(job).ThrowIfCancellationRequested();
                lock (_gate)
                {
                    job.State = "done";
                    job.Percent = 100;
                    job.ResultCount = 0;
                    job.Message = Msg(
                        job.Db + " Cache를 메모리에 올렸습니다. 이제 Tag를 입력하세요.",
                        "已将 " + job.Db + " Cache载入内存。现在可以输入Tag。");
                }
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                MarkCancelled(job);
            }
            catch (Exception ex)
            {
                Fail(job, ex);
            }
        }

        public object PreviewDemolitionText(string text)
        {
            var rows = ParseDemolition(text);
            if (rows.Count == 0)
                throw new PortalInputException(Msg(
                    "철거 대상을 입력하세요. 예: X1,EQP-001",
                    "请输入拆除对象。例: X1,EQP-001"));
            return StoreDraft(rows);
        }

        public object PreviewDemolitionUpload(byte[] bytes, string fileName)
        {
            if (bytes == null || bytes.Length == 0)
                throw new PortalInputException(Msg("파일이 비어 있습니다.", "文件为空。"));

            string ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".xlsm")
                throw new PortalInputException(Msg(
                    "Excel 파일만 올릴 수 있습니다. (xlsx, xlsm)",
                    "只能上传 Excel 文件。(xlsx, xlsm)"));

            string dir = Path.Combine(WorkRoot, "uploads");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Guid.NewGuid().ToString("N") + ext);
            File.WriteAllBytes(path, bytes);
            try
            {
                var loaded = DemolitionExcelReader.Load(path);
                if (!string.IsNullOrEmpty(loaded.ErrorMessage) && (loaded.Rows == null || loaded.Rows.Count == 0))
                    throw new PortalInputException(loaded.ErrorMessage);
                return StoreDraft(loaded.Rows ?? new List<DemolitionInputRow>());
            }
            finally
            {
                try { File.Delete(path); } catch { /* 임시 파일 */ }
            }
        }

        public string StartDemolition(string draftId, string text)
        {
            List<DemolitionInputRow> source;
            if (!string.IsNullOrWhiteSpace(draftId))
            {
                source = CopyDraft(draftId.Trim());
            }
            else
            {
                source = ParseDemolition(text);
                if (source.Count == 0)
                    throw new PortalInputException(Msg(
                        "철거 대상을 입력하세요. 예: X1,EQP-001",
                        "请输入拆除对象。例: X1,EQP-001"));
                EnsureRowCap(source);
            }

            var rows = source.Select(CloneRow).ToList();
            var valid = rows.Where(r => r.IsValid).ToList();
            if (valid.Count == 0)
                throw new PortalInputException(Msg("유효한 EQPID 행이 없습니다.", "没有有效的EQPID行。"));

            string line = valid[0].MappedLine;
            JobRecord job = BeginJob("demolition", line, valid.Count + " eqp");
            job.InputRows = SnapshotRows(rows);
            Task.Run(() => RunDemolition(job, rows));
            return job.Id;
        }

        public bool CancelJob(string id)
        {
            lock (_gate)
            {
                JobRecord job;
                if (string.IsNullOrWhiteSpace(id) || !_jobs.TryGetValue(id.Trim(), out job))
                    return false;
                if (job.State != "running")
                    return true;
                if (job.CancelSource == null)
                    throw new PortalInputException(Msg(
                        "이 작업은 취소할 수 없습니다.",
                        "此作业无法取消。"));
                job.Message = Msg("취소 요청됨", "已请求取消");
                job.CancelSource.Cancel();
                return true;
            }
        }

        public object ClientView(string id)
        {
            lock (_gate)
            {
                JobRecord job;
                if (string.IsNullOrWhiteSpace(id) || !_jobs.TryGetValue(id.Trim(), out job))
                    return null;

                return new
                {
                    id = job.Id,
                    kind = job.Kind,
                    db = job.Db,
                    title = job.Title,
                    state = job.State,
                    percent = job.Percent,
                    creepTo = job.CreepTo,
                    stage = job.Stage,
                    itemsDone = job.ItemsDone,
                    itemsTotal = job.ItemsTotal,
                    currentItem = job.CurrentItem,
                    runSeconds = Math.Round(((job.EndedUtc ?? DateTime.UtcNow) - job.CreatedUtc).TotalSeconds, 1),
                    message = job.Message,
                    error = job.Error,
                    resultCount = job.ResultCount,
                    excelReady = !string.IsNullOrEmpty(job.ExcelPath) && File.Exists(job.ExcelPath),
                    zipReady = !string.IsNullOrEmpty(job.ZipPath) && File.Exists(job.ZipPath),
                    htmlReady = !string.IsNullOrEmpty(job.HtmlPath) && File.Exists(job.HtmlPath),
                    outputDirectory = string.IsNullOrEmpty(job.OutputDirectory)
                        ? JobDirectory(job)
                        : job.OutputDirectory,
                    warnings = job.Warnings.ToList(),
                    summaries = job.Summaries,
                    preview = job.Preview.ToList(),
                    etaSeconds = job.EtaSeconds,
                    linesDone = job.LinesDone,
                    linesTotal = job.LinesTotal,
                    eqpDone = job.EqpDone,
                    eqpTotal = job.EqpTotal,
                    inputRows = job.InputRows == null ? null : job.InputRows.ToList(),
                    summaryTable = job.SummaryTable,
                    summaryTruncated = job.SummaryTruncated,
                    sheetNames = job.SheetNames,
                    sheetTotals = job.SheetTotals,
                    eqpTraced = job.EqpTraced,
                    eqpMissing = job.EqpMissing,
                    eqpNoResult = job.EqpNoResult,
                    eqpErrorCount = job.EqpErrorCount,
                    elapsedSeconds = job.ElapsedSeconds,
                    cancellable = job.CancelSource != null && job.State == "running",
                    issues = job.Issues ?? new List<TraceIssueView>(),
                    issuesTruncated = job.IssuesTruncated,
                    nozzleRows = job.NozzleRows ?? new List<NozzleRowView>()
                };
            }
        }

        public object AnswerChat(string text, string lang, string jobId, string lastTag, IList<string> lastList)
        {
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
                throw new PortalInputException(Msg("질문을 입력하세요.", "请输入问题。"));
            if (raw.Length > 200)
                throw new PortalInputException(Msg("질문이 너무 깁니다.", "问题过长。"));

            JobRecord job = null;
            if (!string.IsNullOrWhiteSpace(jobId))
                job = FindJob(jobId);
            if (job == null || job.State != "done" || (job.Kind != "trace" && job.Kind != "batch"))
                job = LatestTraceJob();

            JobRecord runningJob = RunningJob();

            bool cacheReady;
            string loadedDb;
            DateTime loadedSavedAt;
            lock (_gate)
            {
                loadedDb = _loadedDb;
                loadedSavedAt = _loadedSavedAt;
                cacheReady = !string.IsNullOrEmpty(_loadedDb) && _services.CacheManager.IsInitialized;
            }

            ChatAssist.Match preview = ChatAssist.Classify(raw, lastTag, lastList);
            IList<HistoryRow> historyRows = null;
            if (preview.Intent == "history")
            {
                HistoryResult hist = InspectionHistory.Query(
                    new HistoryQuery { Text = preview.Tag ?? "" },
                    CurrentUser());
                historyRows = hist == null ? null : hist.Rows;
            }

            return ChatAssist.Answer(
                raw,
                lang,
                loadedDb,
                loadedSavedAt,
                cacheReady,
                CanUseExtraTools,
                IsAdmin,
                _services.CacheManager,
                job,
                runningJob,
                GlobalConfig.CacheMaxAgeHours,
                lastTag,
                lastList,
                historyRows);
        }

        private JobRecord RunningJob()
        {
            lock (_gate)
            {
                return _jobs.Values
                    .Where(j => j != null && j.State == "running")
                    .OrderByDescending(j => j.CreatedUtc)
                    .FirstOrDefault();
            }
        }

        private JobRecord LatestTraceJob()
        {
            lock (_gate)
            {
                return _jobs.Values
                    .Where(j => j != null
                        && (j.Kind == "trace" || j.Kind == "batch")
                        && j.State == "done")
                    .OrderByDescending(j => j.CreatedUtc)
                    .FirstOrDefault();
            }
        }

        public object ListJobs()
        {
            lock (_gate)
            {
                DropOldJobs();
                var jobs = _jobs.Values
                    .OrderByDescending(j => j.CreatedUtc)
                    .Take(12)
                    .Select(j => new
                    {
                        id = j.Id,
                        kind = j.Kind,
                        db = j.Db,
                        title = j.Title,
                        state = j.State,
                        created = j.CreatedUtc.ToString("yyyy-MM-dd HH:mm"),
                        message = j.Message,
                        percent = j.Percent,
                        excelReady = !string.IsNullOrEmpty(j.ExcelPath) && File.Exists(j.ExcelPath),
                        htmlReady = !string.IsNullOrEmpty(j.HtmlPath) && File.Exists(j.HtmlPath)
                    })
                    .ToList();
                return new { jobs };
            }
        }

        public string StartNozzle(string db, string keyKind, string text)
        {
            db = RequireDb(db);
            var kind = ParseNozzleKind(keyKind);
            var keys = SplitTags(text);
            if (keys.Count == 0)
                throw new PortalInputException(Msg("노즐 키를 입력하세요.", "请输入 Nozzle Key。"));
            if (keys.Count > MaxBatchTags)
                throw new PortalInputException(Msg(
                    "한 번에 " + MaxBatchTags + "개까지입니다.",
                    "一次最多 " + MaxBatchTags + " 个。"));

            var rows = new List<NozzleTraceInputRow>();
            int n = 1;
            foreach (string key in keys)
            {
                rows.Add(new NozzleTraceInputRow
                {
                    RowNumber = n++,
                    DbName = db,
                    KeyKind = kind,
                    KeyValue = key,
                    LoadStatus = "OK"
                });
            }

            JobRecord job = BeginJob("nozzle", db, keys.Count + " keys");
            Task.Run(() => RunNozzle(job, rows));
            return job.Id;
        }

        public object RunSpareMatch(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            db = RequireMatchingDb(db);
            if (string.IsNullOrWhiteSpace(key))
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));

            EnsureCacheReady(db);
            var request = new SpareNozzleMatchRequest
            {
                LookupKind = ParseSpareLookup(lookupKind),
                Key = key.Trim(),
                OffsetX = offsetX,
                OffsetY = offsetY,
                OffsetZ = offsetZ,
                RadiusMm = SpareNozzleRules.ClampRadiusMm(radiusMm),
                IncludePartialTagMatch = true
            };
            var report = new NearestSpareNozzleMatcher(_services.CacheManager).Run(request);
            return SpareReportView(report);
        }

        /// <summary>Utility Intelligence Workbench — Matching 엔진 재사용 분석 레이어.</summary>
        public object RunUtilityWorkbench(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            db = RequireMatchingDb(db);
            if (string.IsNullOrWhiteSpace(key))
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));

            EnsureCacheReady(db);
            var request = new UtilityWorkbenchRequest
            {
                LookupKind = ParseSpareLookup(lookupKind),
                Key = key.Trim(),
                OffsetX = offsetX,
                OffsetY = offsetY,
                OffsetZ = offsetZ,
                RadiusMm = SpareNozzleRules.ClampRadiusMm(radiusMm),
                IncludePartialTagMatch = true
            };
            var report = new UtilityWorkbenchAnalyzer(_services.CacheManager).Analyze(request);
            return WorkbenchView(report);
        }

        public object RunSpareHeatmap(string db, string utility, string utilityGroup, double tileMm)
        {
            db = RequireHitmapDb(db);
            EnsureCacheReady(db);
            var report = new NearestSpareNozzleMatcher(_services.CacheManager)
                .BuildHeatmap(tileMm > 0 ? tileMm : SpareNozzleRules.DefaultTileMm, utility, utilityGroup);
            return new
            {
                db = report.DbName,
                tileMm = report.TileMm,
                emptyNozzlePocCount = report.EmptyNozzlePocCount,
                tileCount = report.TileCount,
                minTx = report.MinTx,
                maxTx = report.MaxTx,
                minTy = report.MinTy,
                maxTy = report.MaxTy,
                maxNozzleCount = report.MaxNozzleCount,
                maxCapacitySizeSum = report.MaxCapacitySizeSum,
                utilityNames = report.UtilityNames,
                utilityGroupNames = report.UtilityGroupNames,
                byUtility = report.ByUtility.Select(u => new
                {
                    utility = u.UtilityName,
                    nozzleCount = u.NozzleCount,
                    capacitySizeSum = u.CapacitySizeSum
                }).ToList(),
                byUtilityGroup = report.ByUtilityGroup.Select(u => new
                {
                    utilityGroup = u.UtilityGroupName,
                    nozzleCount = u.NozzleCount,
                    capacitySizeSum = u.CapacitySizeSum
                }).ToList(),
                tiles = report.Tiles.Take(5000).Select(t => new
                {
                    tx = t.Tx,
                    ty = t.Ty,
                    centerX = t.CenterX,
                    centerY = t.CenterY,
                    utility = t.UtilityName,
                    utilityGroup = t.UtilityGroupName,
                    nozzleCount = t.NozzleCount,
                    capacitySizeSum = t.CapacitySizeSum
                }).ToList(),
                nozzles = report.Nozzles.Take(20000).Select(n => new
                {
                    tx = n.Tx,
                    ty = n.Ty,
                    instanceId = n.InstanceId.ToString(),
                    ownerId = n.OwnerId.ToString(),
                    name = n.Name,
                    tag = n.Tag,
                    pocName = n.PocName,
                    utility = n.UtilityName,
                    utilityGroup = n.UtilityGroupName,
                    bdi = n.BimDesignInfo,
                    size = n.Size,
                    posX = n.PosX,
                    posY = n.PosY,
                    posZ = n.PosZ
                }).ToList(),
                spaces = report.Spaces.Select(s => new
                {
                    spaceName = s.SpaceName,
                    positionX = s.PositionX,
                    positionY = s.PositionY,
                    positionZ = s.PositionZ,
                    sizeX = s.SizeX,
                    sizeY = s.SizeY,
                    sizeZ = s.SizeZ
                }).ToList(),
                tilesTruncated = report.Tiles.Count > 5000,
                nozzlesTruncated = report.Nozzles.Count > 20000
            };
        }

        public object GetSpareMeta(string db)
        {
            db = RequireHitmapDb(db);
            EnsureCacheReady(db);
            var meta = new NearestSpareNozzleMatcher(_services.CacheManager).BuildFilterMeta();
            return new
            {
                db = meta.DbName,
                utilityNames = meta.UtilityNames,
                utilityGroupNames = meta.UtilityGroupNames,
                utilitiesByGroup = meta.UtilitiesByGroup,
                spaces = meta.Spaces.Select(s => new
                {
                    spaceName = s.SpaceName,
                    positionX = s.PositionX,
                    positionY = s.PositionY,
                    positionZ = s.PositionZ,
                    sizeX = s.SizeX,
                    sizeY = s.SizeY,
                    sizeZ = s.SizeZ
                }).ToList()
            };
        }

        public object PreviewSpareEquipment(string db, string lookupKind, string key)
        {
            db = RequireMatchingDb(db);
            if (string.IsNullOrWhiteSpace(key))
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));

            EnsureCacheReady(db);
            var request = new SpareNozzleMatchRequest
            {
                LookupKind = ParseSpareLookup(lookupKind),
                Key = key.Trim(),
                IncludePartialTagMatch = true
            };
            var preview = new NearestSpareNozzleMatcher(_services.CacheManager).Preview(request);
            var main = preview.Equipment.FirstOrDefault(e => e.IsMainSub1) ?? preview.Equipment.FirstOrDefault();
            SparePocPreview defaultPoc = null;
            if (main != null)
                defaultPoc = main.DefaultPoc;
            return new
            {
                db = preview.DbName,
                key = preview.InputKey,
                lookupKind = preview.LookupKind,
                equipmentCount = preview.EquipmentCount,
                warnings = preview.Warnings,
                defaultEquip = main == null ? null : new
                {
                    tag = main.Tag,
                    name = main.Name,
                    constructionCode = main.ConstructionCode,
                    sub1 = main.Sub1Name,
                    numericId = main.NumericId,
                    isMainSub1 = main.IsMainSub1,
                    posX = main.PosX,
                    posY = main.PosY,
                    posZ = main.PosZ,
                    defaultPoc = defaultPoc == null ? null : new
                    {
                        pocId = defaultPoc.PocId.ToString(),
                        pocName = defaultPoc.PocName,
                        utility = defaultPoc.UtilityName,
                        size = defaultPoc.Size,
                        posX = defaultPoc.PosX,
                        posY = defaultPoc.PosY,
                        posZ = defaultPoc.PosZ
                    }
                },
                equipment = preview.Equipment.Select(e => new
                {
                    tag = e.Tag,
                    name = e.Name,
                    constructionCode = e.ConstructionCode,
                    sub1 = e.Sub1Name,
                    numericId = e.NumericId,
                    isMainSub1 = e.IsMainSub1,
                    posX = e.PosX,
                    posY = e.PosY,
                    posZ = e.PosZ,
                    pocCount = e.Pocs.Count,
                    defaultPocName = e.DefaultPoc != null ? e.DefaultPoc.PocName : null
                }).ToList()
            };
        }

        public byte[] BuildSpareExcel(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            var report = RunSpareMatchInternal(db, lookupKind, key, offsetX, offsetY, offsetZ, radiusMm);
            return SpareNozzleExcelReport.Build(report);
        }

        public string BuildSpareHtml(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            var report = RunSpareMatchInternal(db, lookupKind, key, offsetX, offsetY, offsetZ, radiusMm);
            return SpareNozzleHtmlReport.Build(report);
        }

        public UtilityWorkbenchReport RunUtilityWorkbenchInternal(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            db = RequireMatchingDb(db);
            if (string.IsNullOrWhiteSpace(key))
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));
            EnsureCacheReady(db);
            var request = new UtilityWorkbenchRequest
            {
                LookupKind = ParseSpareLookup(lookupKind),
                Key = key.Trim(),
                OffsetX = offsetX,
                OffsetY = offsetY,
                OffsetZ = offsetZ,
                RadiusMm = SpareNozzleRules.ClampRadiusMm(radiusMm),
                IncludePartialTagMatch = true
            };
            return new UtilityWorkbenchAnalyzer(_services.CacheManager).Analyze(request);
        }

        public byte[] BuildWorkbenchExcel(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            return UtilityWorkbenchExcelReport.Build(
                RunUtilityWorkbenchInternal(db, lookupKind, key, offsetX, offsetY, offsetZ, radiusMm));
        }

        public string BuildWorkbenchHtml(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            return UtilityWorkbenchHtmlReport.Build(
                RunUtilityWorkbenchInternal(db, lookupKind, key, offsetX, offsetY, offsetZ, radiusMm));
        }

        private SpareNozzleMatchReport RunSpareMatchInternal(
            string db,
            string lookupKind,
            string key,
            double offsetX,
            double offsetY,
            double offsetZ,
            double radiusMm)
        {
            db = RequireMatchingDb(db);
            if (string.IsNullOrWhiteSpace(key))
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));
            EnsureCacheReady(db);
            var request = new SpareNozzleMatchRequest
            {
                LookupKind = ParseSpareLookup(lookupKind),
                Key = key.Trim(),
                OffsetX = offsetX,
                OffsetY = offsetY,
                OffsetZ = offsetZ,
                RadiusMm = SpareNozzleRules.ClampRadiusMm(radiusMm),
                IncludePartialTagMatch = true
            };
            return new NearestSpareNozzleMatcher(_services.CacheManager).Run(request);
        }

        public byte[] BuildSpareHeatmapExcel(string db, string utility, string utilityGroup, double tileMm)
        {
            db = RequireHitmapDb(db);
            EnsureCacheReady(db);
            var report = new NearestSpareNozzleMatcher(_services.CacheManager)
                .BuildHeatmap(tileMm > 0 ? tileMm : SpareNozzleRules.DefaultTileMm, utility, utilityGroup);
            return SpareNozzleExcelReport.BuildHeatmap(report);
        }

        private static SpareLookupKind ParseSpareLookup(string kind)
        {
            if (string.Equals(kind, "construction", StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, "constructioncode", StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, "code", StringComparison.OrdinalIgnoreCase))
                return SpareLookupKind.ConstructionCode;
            return SpareLookupKind.Tag;
        }

        private static object WorkbenchView(UtilityWorkbenchReport report)
        {
            if (report == null)
                return new { error = "null" };
            return new
            {
                db = report.DbName,
                key = report.InputKey,
                lookupKind = report.LookupKind,
                analyzedUtc = report.AnalyzedUtc,
                floorSource = report.FloorSource,
                floorConfidence = report.FloorConfidence,
                supplyModelScope = report.SupplyModelScope,
                supplyModelNote = report.SupplyModelNote,
                equipmentCount = report.EquipmentCount,
                totalDemandSlpm = report.TotalDemandSlpm,
                localSpareSlpm = report.LocalSpareSlpm,
                localConnectedSlpm = report.LocalConnectedSlpm,
                supplyMarginSlpm = report.SupplyMarginSlpm,
                deficitUtilityCount = report.DeficitUtilityCount,
                placedNozzleCount = report.PlacedNozzleCount,
                betterNozzleCount = report.BetterNozzleCount,
                overallStatus = report.OverallStatusText,
                overallSatisfactionRatePct = report.OverallSatisfactionRatePct,
                warnings = report.Warnings,
                dataQuality = report.DataQuality == null ? null : new
                {
                    floorAssignment = report.DataQuality.FloorAssignment,
                    demandConversion = report.DataQuality.DemandConversion,
                    spareCapacity = report.DataQuality.SpareCapacity,
                    systemSupply = report.DataQuality.SystemSupply,
                    distanceKind = report.DataQuality.DistanceKind,
                    unit = report.DataQuality.Unit,
                    sizeToSlpmSource = report.DataQuality.SizeToSlpmSource,
                    notes = report.DataQuality.Notes
                },
                mapPoints = (report.MapPoints ?? new List<WorkbenchMapPoint>()).Select(p => new
                {
                    kind = p.Kind,
                    id = p.Id,
                    label = p.Label,
                    floorId = p.FloorId,
                    utility = p.Utility,
                    x = p.X,
                    y = p.Y,
                    z = p.Z,
                    slpm = p.Slpm,
                    status = p.Status
                }).ToList(),
                equipment = report.Equipment.Select(e => new
                {
                    equipmentId = e.EquipmentId.ToString("D"),
                    tag = e.Tag,
                    name = e.Name,
                    constructionCode = e.ConstructionCode,
                    sub1 = e.Sub1Name,
                    sub2 = e.Sub2Name,
                    floorId = e.FloorId,
                    floorUncertain = e.FloorUncertain,
                    posX = e.PosX,
                    posY = e.PosY,
                    posZ = e.PosZ,
                    pocCount = e.PocCount,
                    demandSlpm = e.DemandSlpm
                }).ToList(),
                demandLines = (report.DemandLines ?? new List<WorkbenchDemandLine>()).Select(l => new
                {
                    equipmentId = l.EquipmentId.ToString("D"),
                    tag = l.Tag,
                    objectName = l.ObjectName,
                    constructionCode = l.ConstructionCode,
                    floorId = l.FloorId,
                    equipPocId = l.EquipPocId.ToString("D"),
                    equipPocName = l.EquipPocName,
                    utility = l.Utility,
                    equipSize = l.EquipSize,
                    demandSlpm = l.DemandSlpm,
                    slpmSource = l.SlpmSource,
                    slpmTableMiss = l.SlpmTableMiss
                }).ToList(),
                assignments = (report.Assignments ?? new List<WorkbenchAssignmentRow>()).Select(a => new
                {
                    equipmentId = a.EquipmentId.ToString("D"),
                    tag = a.Tag,
                    objectName = a.ObjectName,
                    constructionCode = a.ConstructionCode,
                    floorId = a.FloorId,
                    utility = a.Utility,
                    equipPocId = a.EquipPocId.ToString("D"),
                    equipPocName = a.EquipPocName,
                    equipSize = a.EquipSize,
                    equipSlpm = a.EquipSlpm,
                    nozzlePocId = a.NozzlePocId == Guid.Empty ? null : a.NozzlePocId.ToString("D"),
                    nozzleOwnerId = a.NozzleOwnerId == Guid.Empty ? null : a.NozzleOwnerId.ToString("D"),
                    nozzleTag = a.NozzleTag,
                    nozzleName = a.NozzleName,
                    nozzleUtility = a.NozzleUtility,
                    nozzleSize = a.NozzleSize,
                    nozzleSlpm = a.NozzleSlpm,
                    nozzleBdi = a.NozzleBdi,
                    nozzleNumber = a.NozzleNumber,
                    bdiMatched = a.BdiMatched,
                    utMapped = a.UtMapped,
                    distanceM = a.DistanceM,
                    score = a.Score,
                    sizeCapacitySlots = a.SizeCapacitySlots,
                    status = a.Status,
                    alternatives = (a.Alternatives ?? new List<WorkbenchRecommendation>()).Select(MapRec).ToList()
                }).ToList(),
                floors = report.Floors.Select(f => new
                {
                    floorId = f.FloorId,
                    equipmentCount = f.EquipmentCount,
                    pocCount = f.PocCount,
                    utCount = f.UtCount,
                    demandSlpm = f.DemandSlpm,
                    localSpareSlpm = f.LocalSpareSlpm,
                    localConnectedSlpm = f.LocalConnectedSlpm,
                    marginSlpm = f.MarginSlpm,
                    utilizationRatio = f.UtilizationRatio,
                    satisfactionRatePct = f.SatisfactionRatePct,
                    bdiSupplySlpm = f.BdiSupplySlpm,
                    deficitSupplySlpm = f.DeficitSupplySlpm,
                    betterNozzleCount = f.BetterNozzleCount,
                    placedNozzleCount = f.PlacedNozzleCount,
                    affectedUtilityCount = f.AffectedUtilityCount,
                    status = f.StatusText,
                    hasUncertainFloorPoints = f.HasUncertainFloorPoints
                }).ToList(),
                utilities = report.Utilities.Select(u => new
                {
                    utility = u.Utility,
                    floorId = u.FloorId,
                    equipmentCount = u.EquipmentCount,
                    equipPocCount = u.EquipPocCount,
                    placedNozzleCount = u.PlacedNozzleCount,
                    codeTaggedNozzleCount = u.CodeTaggedNozzleCount,
                    spareBdiNozzleCount = u.SpareBdiNozzleCount,
                    mappedUtilities = u.MappedUtilities,
                    demandSlpm = u.DemandSlpm,
                    localConnectedSlpm = u.LocalConnectedSlpm,
                    localSpareSlpm = u.LocalSpareSlpm,
                    remainingSpareSlpm = u.RemainingSpareSlpm,
                    deficitSlpm = u.DeficitSlpm,
                    marginSlpm = u.MarginSlpm,
                    satisfactionRatePct = u.SatisfactionRatePct,
                    bdiEligibleSlpm = u.BdiEligibleSlpm,
                    assignedNozzleSlpm = u.AssignedNozzleSlpm,
                    assignedSatPct = u.AssignedSatPct,
                    status = u.StatusText,
                    spareCandidateCount = u.SpareCandidateCount,
                    recommendations = u.Recommendations.Select(MapRec).ToList()
                }).ToList(),
                deficits = report.Deficits.Select(d => new
                {
                    floorId = d.FloorId,
                    utility = d.Utility,
                    demandSlpm = d.DemandSlpm,
                    availableSpareSlpm = d.AvailableSpareSlpm,
                    deficitSlpm = d.DeficitSlpm,
                    satisfactionRatePct = d.SatisfactionRatePct,
                    affectedEquipmentCount = d.AffectedEquipmentCount,
                    potentialSpareCount = d.PotentialSpareCount,
                    recommendationStatus = d.RecommendationStatus,
                    recommendations = d.Recommendations.Select(MapRec).ToList()
                }).ToList()
            };
        }

        private static object MapRec(WorkbenchRecommendation r)
        {
            return new
            {
                rank = r.Rank,
                nozzleTag = r.NozzleTag,
                nozzleName = r.NozzleName,
                nozzlePocId = r.NozzlePocId == Guid.Empty ? null : r.NozzlePocId.ToString("D"),
                nozzleOwnerId = r.NozzleOwnerId == Guid.Empty ? null : r.NozzleOwnerId.ToString("D"),
                nozzleBdi = r.NozzleBdi,
                utility = r.Utility,
                floorId = r.FloorId,
                floorUncertain = r.FloorUncertain,
                distanceM = r.DistanceM,
                floorDeltaM = r.FloorDeltaM,
                capacitySlpm = r.CapacitySlpm,
                requiredSlpm = r.RequiredSlpm,
                remainingAfterAllocSlpm = r.RemainingAfterAllocSlpm,
                nozzleSize = r.NozzleSize,
                equipSize = r.EquipSize,
                bdiMatched = r.BdiMatched,
                capacityVerified = r.CapacityVerified,
                capacityNote = r.CapacityNote,
                status = r.Status,
                score = r.Score,
                why = r.Why,
                distanceKind = r.DistanceKind,
                nozzleX = r.NozzleX,
                nozzleY = r.NozzleY,
                nozzleZ = r.NozzleZ,
                equipX = r.EquipX,
                equipY = r.EquipY,
                equipZ = r.EquipZ
            };
        }

        private static object SpareReportView(SpareNozzleMatchReport report)
        {
            return new
            {
                db = report.DbName,
                key = report.InputKey,
                lookupKind = report.LookupKind,
                offsetX = report.OffsetX,
                offsetY = report.OffsetY,
                offsetZ = report.OffsetZ,
                radiusMm = report.RadiusMm,
                equipmentCount = report.EquipmentCount,
                matched = report.MatchedCount,
                skipped = report.SkippedCount,
                unmatched = report.UnmatchedCount,
                slaExceeded = report.SlaExceededCount,
                flowNg = report.FlowNgCount,
                betterAlt = report.BetterAltCount,
                warnings = report.Warnings,
                rows = report.Rows
                    .Select(r => new
                {
                    status = string.IsNullOrEmpty(r.StatusTextKo) ? r.StatusText : r.StatusTextKo,
                    statusEn = r.StatusText,
                    reason = string.IsNullOrEmpty(r.ExcludeReasonKo) ? r.ExcludeReason : r.ExcludeReasonKo,
                    reasonEn = r.ExcludeReason,
                    gray = r.GrayExcluded,
                    eqpTag = r.EquipmentTag,
                    eqpName = r.EquipmentName,
                    eqpNumericId = r.EquipmentNumericId == 0 ? (long?)null : r.EquipmentNumericId,
                    constructionCode = r.ConstructionCode,
                    sub1 = r.Sub1Name,
                    sub2 = r.Sub2Name,
                    equipPocId = r.EquipPocId == Guid.Empty ? null : r.EquipPocId.ToString(),
                    equipPocName = r.EquipPocName,
                    ut = r.UtilityName,
                    utGroup = r.UtilityGroupName,
                    utId = r.UtilityId == Guid.Empty ? null : r.UtilityId.ToString("D"),
                    mappedUt = r.MappedUtilityNames,
                    mappedUtIds = r.MappedUtilityIds,
                    equipSize = r.EquipSize,
                    equipX = r.EquipX,
                    equipY = r.EquipY,
                    equipZ = r.EquipZ,
                    equipNodeX = r.EquipNodeX,
                    equipNodeY = r.EquipNodeY,
                    equipNodeZ = r.EquipNodeZ,
                    nozzleTag = r.NozzleTag,
                    nozzleName = r.NozzleName,
                    nozzlePocId = r.NozzlePocId == Guid.Empty ? null : r.NozzlePocId.ToString(),
                    nozzleNumericId = r.NozzleNumericId == 0 ? (long?)null : r.NozzleNumericId,
                    nozzleConnTag = r.NozzleConnTag,
                    nozzleSize = r.NozzleSize,
                    nozzleX = r.NozzleX,
                    nozzleY = r.NozzleY,
                    nozzleZ = r.NozzleZ,
                    distanceM = Math.Round(r.DistanceM, 3),
                    score = r.Score,
                    slaExceeded = r.SlaExceeded,
                    bdiMatched = r.BdiMatched,
                    nozzleBdi = r.NozzleBdiConstructionCode,
                    betterAlt = r.BetterAltAvailable,
                    betterAltName = r.BetterAltNozzleName ?? r.BetterAltNozzleTag,
                    betterAltPocId = r.BetterAltNozzlePocId == Guid.Empty ? null : r.BetterAltNozzlePocId.ToString(),
                    betterAltNumericId = r.BetterAltNozzleNumericId == 0 ? (long?)null : r.BetterAltNozzleNumericId,
                    betterAltSize = r.BetterAltNozzleSize,
                    betterAltDistanceM = r.BetterAltAvailable ? Math.Round(r.BetterAltDistanceM, 3) : (double?)null,
                    betterAltBdi = r.BetterAltNozzleBdi,
                    equipSlpm = r.EquipSlpm,
                    nozzleSlpm = r.NozzleSlpm,
                    flowMargin = r.FlowMargin,
                    flowNg = r.FlowNg,
                    capacitySlots = r.CapacitySlots,
                    capacityUsedAfter = r.CapacityUsedAfter
                }).ToList()
            };
        }

        /// <summary>Digital Twin. x2_m Cache 필수. TraceEngine 재사용, Excel job 없음.</summary>
        public object BuildTwinScene(string db, string lookupKind, string key, int maxHops, int maxPipes)
        {
            db = RequireTwinDb(db);
            key = RequireTwinKey(key);
            EnsureCacheReady(db);
            bool byCode = IsConstructionLookup(lookupKind);
            var eq = TwinSceneBuilder.ResolveEquipment(
                _services.CacheManager, byCode, key.Trim(), true);
            if (eq == null)
                throw new PortalInputException(Msg(
                    "설비를 찾지 못했습니다: " + key,
                    "未找到设备: " + key));
            return TwinSceneBuilder.BuildScene(_services.CacheManager, eq, maxHops, maxPipes);
        }

        /// <summary>
        /// Pipe 결과 drill-down용 형상 미리보기. Admin 게이트 없이 동일 Cache·x2_m만 사용.
        /// 설계상태 색상 KPI 없음 — POC↔POC 직선·장비 박스.
        /// </summary>
        public object BuildPipeGeometryPreview(string db, string lookupKind, string key, int maxHops, int maxPipes)
        {
            return BuildTwinScene(db, lookupKind, key, maxHops, maxPipes);
        }

        /// <summary>이슈 설비용 TraceSketch HTML (Summary HTML과 동일 6면·UT·POC STATUS). Drawing Excel 시트 없음.</summary>
        public string BuildEquipSketchHtml(string jobId, string tag)
        {
            JobRecord job = FindJob(jobId);
            if (job == null)
                throw new PortalInputException(Msg("작업을 찾을 수 없습니다.", "找不到作业。"));
            tag = (tag ?? "").Trim();
            if (tag.Length == 0)
                throw new PortalInputException(Msg("설비 ID가 없습니다.", "没有设备 ID。"));
            EnsureCacheReady(job.Db);
            var engine = _services.CreateTraceEngine();
            var results = engine.RunTrace(
                    tag, 0, false, CancellationToken.None,
                    includePartialTagMatch: true,
                    byConstructionCode: job.ByConstructionCode)
                ?? new List<TraceResult>();
            var summaries = EquipmentSummaryBuilder.Build(results);
            string safe = string.Join("_", tag.Split(Path.GetInvalidFileNameChars()));
            if (safe.Length > 40) safe = safe.Substring(0, 40);
            string path = Path.Combine(JobDirectory(job), "equip-" + safe + ".html");
            bool ddw = DdwLine.IsCacheKey(job.Db);
            bool zh = IsChineseUi();
            TraceSketch.WriteHtml(path, summaries, job.Db, results, _services.CacheManager, ddw, zh);
            return path;
        }

        public byte[] BuildIssueTableExcel(string jobId)
        {
            JobRecord job = FindJob(jobId);
            if (job == null)
                throw new PortalInputException(Msg("작업을 찾을 수 없습니다.", "找不到作业。"));
            var rows = (job.Summaries ?? new List<EquipmentTraceSummary>())
                .Where(IsIssueSummaryRow)
                .OrderByDescending(s => s.TotalLength)
                .ToList();
            bool zh = IsChineseUi();
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage())
            {
                var ws = package.Workbook.Worksheets.Add("Issues");
                string[] headers = zh
                    ? new[] { "EQ Code", "Result", "设备数量", "POC", "Issues", "Length(m)", "设计者", "Company" }
                    : new[] { "EQ Code", "Result", "설비수량", "POC", "Issues", "Length(m)", "설계자", "Company" };
                for (int i = 0; i < headers.Length; i++)
                {
                    var cell = ws.Cells[1, i + 1];
                    cell.Value = headers[i];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    cell.Style.Fill.BackgroundColor.SetColor(Color.LightGray);
                    cell.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                }
                int r = 2;
                foreach (var s in rows)
                {
                    ws.Cells[r, 1].Value = s.EquipmentTag;
                    ws.Cells[r, 2].Value = LocalizePlacement(s.CheckResult, zh);
                    ws.Cells[r, 3].Value = s.EquipmentCount;
                    ws.Cells[r, 4].Value = s.TotalPocCount;
                    ws.Cells[r, 5].Value = s.CountERR;
                    ws.Cells[r, 6].Value = Math.Round(s.TotalLength, 1);
                    ws.Cells[r, 7].Value = s.LatestUserName;
                    ws.Cells[r, 8].Value = s.LatestCompanyName;
                    r++;
                }
                int lastRow = Math.Max(1, r - 1);
                ws.View.FreezePanes(2, 1);
                ExcelLook.Table(ws, 1, 1, lastRow, headers.Length);
                ws.Cells[1, 1, lastRow, headers.Length].AutoFitColumns();
                return package.GetAsByteArray();
            }
        }

        private static bool IsIssueSummaryRow(EquipmentTraceSummary s)
        {
            if (s == null) return false;
            if (!string.IsNullOrEmpty(s.Placement)) return true;
            if (string.Equals(s.CheckResult, "FAIL", StringComparison.OrdinalIgnoreCase)) return true;
            return s.CountERR > 0;
        }

        public byte[] BuildEqCodeTemplate()
        {
            return EqCodeTemplate.BuildX2mBytes();
        }

        public object GetSaveDefaults()
        {
            string dir = ShellIo.AutoHookupResultDirectory(CurrentUser(), create: false);
            return new
            {
                defaultDirectory = dir,
                userName = CurrentUser(),
                namingHint = "jHook_{eq}_{code}_{user}_yyyyMMdd_HHmmss + jHook_Summary_{user}_{count}_yyyyMMdd_HHmmss"
            };
        }

        public object PickSaveFolder(string startDirectory)
        {
            string chosen = ShellIo.PickFolder(startDirectory);
            if (string.IsNullOrWhiteSpace(chosen))
                return new { cancelled = true, directory = (string)null };
            return new { cancelled = false, directory = chosen };
        }

        public object OpenSaveFolder(string directory)
        {
            ShellIo.OpenFolder(directory);
            return new { ok = true, directory = Path.GetFullPath(directory.Trim()) };
        }

        public object ExportJobFiles(string jobId, string directory, bool excel, bool html)
        {
            JobRecord job = FindJob(jobId);
            if (job == null)
                throw new PortalInputException(Msg("작업을 찾을 수 없습니다.", "找不到作业。"));
            if (!excel && !html)
                throw new PortalInputException(Msg(
                    "Excel 또는 HTML 중 하나 이상 선택하세요.",
                    "请至少选择 Excel 或 HTML。"));

            // 클라이언트 directory는 무시. 항상 HookupResult_{user}_yyyyMMdd 자동 생성.
            string targetDir = ShellIo.AutoHookupResultDirectory(CurrentUser(), create: true);
            ShellIo.EnsureWritableDirectory(targetDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string user = SafeFilePart(CurrentUser(), 40);
            if (string.IsNullOrEmpty(user) || user == "-")
                user = "USER";
            var summaries = (job.Summaries ?? new List<EquipmentTraceSummary>())
                .Where(s => s != null)
                .ToList();
            var equipRows = summaries.Where(KeepsEquipExcel).ToList();
            string summaryBase = SafeFile("jHook_Summary_" + user + "_" + equipRows.Count + "_" + stamp);
            var saved = new List<object>();
            if (excel && equipRows.Count > 0)
            {
                int hold = Math.Max(1, Math.Min(99, job.Percent > 0 ? job.Percent : 99));
                EnsureLoaded(job.Db, job, hold, hold);
            }
            lock (_gate)
            {
                if (excel)
                {
                    int equipSaved = 0;
                    foreach (var row in equipRows)
                    {
                        string code = SafeFilePart(row.UploadConstructionCode, 40);
                        string destName = SafeFile(
                            "jHook_" + SafeFilePart(row.EquipmentTag, 40) + "_" + code + "_" + user + "_" + stamp) + ".xlsx";
                        string dest = Path.Combine(targetDir, destName);
                        if (TryWriteEquipExcel(job, row, dest))
                        {
                            row.ExcelFilePath = dest;
                            saved.Add(new { kind = "excel-equip", path = dest, fileName = Path.GetFileName(dest) });
                            equipSaved++;
                        }
                    }

                    if (summaries.Count == 0 && !string.IsNullOrEmpty(job.ExcelPath) && File.Exists(job.ExcelPath)
                        && !IsSummaryExcelPath(job.ExcelPath))
                    {
                        // 요약 행이 아직 없으면 단건 파일을 summary 이름으로만 복사
                        string dest = ShellIo.CopyArtifact(job.ExcelPath, targetDir, summaryBase + ".xlsx");
                        saved.Add(new { kind = "excel", path = dest, fileName = Path.GetFileName(dest) });
                    }
                    else if (summaries.Count > 0)
                    {
                        // 설비 1대면 Summary.xlsx 생략. 개별 jHook_{EQ}_… 만 둔다.
                        if (equipRows.Count > 1)
                        {
                            string summaryPath = Path.Combine(targetDir, summaryBase + ".xlsx");
                            _services.ExcelReport.SaveBatchSummaryReport(
                                summaryPath,
                                summaries,
                                job.Db,
                                includeSketch: false,
                                details: null,
                                cache: null,
                                upload: job.UploadRows,
                                writeDrawingSheet: false);
                            saved.Add(new { kind = "excel", path = summaryPath, fileName = Path.GetFileName(summaryPath) });
                            job.ExcelPath = summaryPath;
                        }
                        else if (equipSaved > 0)
                        {
                            // 단건: 방금 쓴 개별 엑셀을 job 경로로 둔다.
                            var last = equipRows[0];
                            if (!string.IsNullOrEmpty(last.ExcelFilePath))
                                job.ExcelPath = last.ExcelFilePath;
                        }
                        if (equipRows.Count > 0 && equipSaved == 0)
                        {
                            throw new PortalInputException(Msg(
                                "설비별 개별 Excel을 만들지 못했습니다. Trace를 다시 실행한 뒤 저장하세요.",
                                "未能生成按设备的 Excel。请重新 Trace 后再保存。"));
                        }
                    }
                    else
                    {
                        throw new PortalInputException(Msg(
                            "Excel 파일이 아직 없습니다.",
                            "Excel 文件还不存在。"));
                    }
                }
                if (html)
                {
                    if (string.IsNullOrEmpty(job.HtmlPath) || !File.Exists(job.HtmlPath))
                        throw new PortalInputException(Msg(
                            "HTML 요약이 아직 없습니다. Option에서 HTML을 켠 뒤 Trace하세요.",
                            "HTML 摘要还不存在。请在 Option 中开启 HTML 后再 Trace。"));
                    string dest = ShellIo.CopyArtifact(job.HtmlPath, targetDir, summaryBase + ".html");
                    saved.Add(new { kind = "html", path = dest, fileName = Path.GetFileName(dest) });
                }
                job.OutputDirectory = targetDir;
            }
            return new
            {
                ok = true,
                directory = targetDir,
                baseName = summaryBase,
                files = saved
            };
        }

        private static bool KeepsEquipExcel(EquipmentTraceSummary summary)
        {
            if (summary == null)
                return false;
            if (string.Equals(summary.Placement, BatchPlacement.Unplaced, StringComparison.Ordinal))
                return false;
            if (string.Equals(summary.Placement, BatchPlacement.Undesigned, StringComparison.Ordinal))
                return false;
            return !string.IsNullOrWhiteSpace(summary.EquipmentTag);
        }

        /// <summary>
        /// 배치 한 키의 결과에서 설비 Tag별 개별 엑셀을 작업 폴더에 쓴다.
        /// </summary>
        private int SaveEquipExcelFiles(
            JobRecord job,
            string outputDir,
            List<EquipmentTraceSummary> part,
            List<TraceResult> results,
            bool writeHtmlBeside)
        {
            if (part == null || part.Count == 0 || results == null)
                return 0;
            int saved = 0;
            foreach (var row in part)
            {
                if (!KeepsEquipExcel(row))
                    continue;
                var details = DetailsForEquipment(results, row.EquipmentTag);
                if (details.Count == 0)
                    continue;
                string equipPath = Path.Combine(outputDir, UniqueFileName(
                    outputDir,
                    Path.GetFileNameWithoutExtension(TraceExcelFileName(job.Db, row.EquipmentTag)),
                    ".xlsx"));
                _services.ExcelReport.SaveSingleFileReport(
                    equipPath,
                    details,
                    _services.CacheManager,
                    writeHtmlBeside,
                    job.UploadRows,
                    job.WritePipe,
                    job.WriteBom,
                    writeDrawingSheet: false);
                if (!File.Exists(equipPath))
                    continue;
                row.ExcelFilePath = equipPath;
                saved++;
            }
            return saved;
        }

        private bool TryWriteEquipExcel(JobRecord job, EquipmentTraceSummary row, string destPath)
        {
            if (job == null || row == null || string.IsNullOrWhiteSpace(destPath))
                return false;

            var details = DetailsForEquipment(job.DetailResults, row.EquipmentTag);
            if (details.Count > 0)
            {
                _services.ExcelReport.SaveSingleFileReport(
                    destPath,
                    details,
                    _services.CacheManager,
                    includeSketch: false,
                    job.UploadRows,
                    job.WritePipe,
                    job.WriteBom,
                    writeDrawingSheet: false);
                return File.Exists(destPath);
            }

            string src = ResolveEquipExcelPath(job, row);
            if (string.IsNullOrEmpty(src) || !File.Exists(src) || IsSummaryExcelPath(src))
                return false;
            ShellIo.CopyArtifact(src, Path.GetDirectoryName(destPath), Path.GetFileName(destPath));
            return File.Exists(destPath);
        }

        private static List<TraceResult> DetailsForEquipment(IList<TraceResult> results, string equipmentTag)
        {
            var list = new List<TraceResult>();
            if (results == null || string.IsNullOrWhiteSpace(equipmentTag))
                return list;
            for (int i = 0; i < results.Count; i++)
            {
                var row = results[i];
                if (row == null || BatchPlacement.IsSkipped(row))
                    continue;
                if (!string.Equals(row.StartEquipmentTag, equipmentTag, StringComparison.OrdinalIgnoreCase))
                    continue;
                list.Add(row);
            }
            return list;
        }

        private static bool IsSummaryExcelPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            string name = Path.GetFileName(path) ?? "";
            if (string.Equals(name, "Summary.xlsx", StringComparison.OrdinalIgnoreCase))
                return true;
            return name.IndexOf("jHook_Summary_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ResolveEquipExcelPath(JobRecord job, EquipmentTraceSummary row)
        {
            if (row != null && !string.IsNullOrEmpty(row.ExcelFilePath) && File.Exists(row.ExcelFilePath)
                && !IsSummaryExcelPath(row.ExcelFilePath))
                return row.ExcelFilePath;
            if (job == null)
                return null;
            // Summary.xlsx / jHook_Summary_* 는 개별 원본으로 쓰지 않는다.
            string dir = job.OutputDirectory;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                dir = JobDirectory(job);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || row == null)
                return null;
            string safe = SafeFilePart(row.EquipmentTag, 24);
            foreach (string file in Directory.EnumerateFiles(dir, "*.xlsx"))
            {
                string name = Path.GetFileName(file);
                if (IsSummaryExcelPath(file))
                    continue;
                if (name.IndexOf(safe, StringComparison.OrdinalIgnoreCase) >= 0)
                    return file;
            }
            return null;
        }

        private static bool IsChineseUi()
        {
            return string.Equals(WebLocalStore.Pick("ko", "zh"), "zh", StringComparison.OrdinalIgnoreCase);
        }

        private static string LocalizePlacement(string value, bool zh)
        {
            if (string.IsNullOrEmpty(value) || !zh)
                return value ?? "";
            if (string.Equals(value, BatchPlacement.Unplaced, StringComparison.Ordinal))
                return "未布置设备";
            if (string.Equals(value, BatchPlacement.Undesigned, StringComparison.Ordinal))
                return "未设计布置设备";
            if (string.Equals(value, BatchPlacement.IntegrityIssue, StringComparison.Ordinal))
                return "设备匹配错误";
            return value;
        }

        private static int JobEquipmentCount(JobRecord job)
        {
            if (job == null) return 0;
            if (job.Summaries != null && job.Summaries.Count > 0)
                return job.Summaries.Count(KeepsEquipExcel);
            if (job.ResultCount > 0)
                return job.ResultCount;
            if (job.EqpTraced > 0)
                return job.EqpTraced;
            if (job.EqpTotal > 0)
                return job.EqpTotal;
            return 0;
        }

        public object SearchTwinEquipment(string db, string lookupKind, string key, int limit)
        {
            db = RequireTwinDb(db);
            key = RequireTwinKey(key);
            EnsureCacheReady(db);
            bool byCode = IsConstructionLookup(lookupKind);
            return TwinSceneBuilder.SearchEquipment(_services.CacheManager, byCode, key.Trim(), limit);
        }

        public object GetTwinObject(string db, string objectType, string id)
        {
            db = RequireTwinDb(db);
            EnsureCacheReady(db);
            Guid guid;
            if (!Guid.TryParse((id ?? "").Trim(), out guid) || guid == Guid.Empty)
                throw new PortalInputException(Msg("객체 ID가 올바르지 않습니다.", "对象 ID 无效。"));
            var detail = TwinSceneBuilder.BuildObjectDetail(_services.CacheManager, objectType, guid);
            if (detail == null)
                throw new PortalInputException(Msg("객체를 찾지 못했습니다.", "未找到对象。"));
            return detail;
        }

        public object RunTwinTrace(string db, string lookupKind, string key)
        {
            db = RequireTwinDb(db);
            key = RequireTwinKey(key);
            EnsureCacheReady(db);
            bool byCode = IsConstructionLookup(lookupKind);
            var engine = _services.CreateTraceEngine();
            var results = engine.RunTrace(
                    key.Trim(), 0, false, CancellationToken.None,
                    includePartialTagMatch: true,
                    byConstructionCode: byCode)
                ?? new List<TraceResult>();
            return TwinSceneBuilder.BuildTraceDto(results, key.Trim(), _services.CacheManager);
        }

        public object GetTwinSpaces(string db)
        {
            db = RequireTwinDb(db);
            EnsureCacheReady(db);
            return TwinSceneBuilder.BuildSpaces(_services.CacheManager);
        }

        public object GetTwinChanges(string db, string since, int limit)
        {
            db = RequireTwinDb(db);
            EnsureCacheReady(db);
            DateTime? sinceDt = null;
            DateTime parsed;
            if (!string.IsNullOrWhiteSpace(since)
                && DateTime.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out parsed))
                sinceDt = parsed;
            return TwinSceneBuilder.BuildChangeRadar(_services.CacheManager, sinceDt, limit);
        }

        public object BuildTwinReviewPack(string db, string title, JToken scene, JToken trace, JToken notes)
        {
            db = RequireTwinDb(db);
            string cacheLabel = db;
            DateTime savedAt;
            int version;
            string source;
            if (CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source))
                cacheLabel = db + " · cache " + savedAt.ToString("yyyy-MM-dd HH:mm") + " · v" + version;

            var noteList = new List<object>();
            if (notes != null && notes.Type == JTokenType.Array)
            {
                foreach (var n in (JArray)notes)
                    noteList.Add(n);
            }

            string html = TwinSceneBuilder.BuildReviewHtml(
                string.IsNullOrWhiteSpace(title) ? "Twin Review Pack" : title.Trim(),
                scene,
                trace,
                noteList,
                cacheLabel);
            return new { html, cacheLabel };
        }

        private string RequireTwinDb(string db)
        {
            db = RequireDb(db);
            if (!string.Equals(db, "x2_m", StringComparison.OrdinalIgnoreCase))
                throw new PortalInputException(Msg(
                    "Digital Twin은 X2-M(x2_m) Cache만 지원합니다.",
                    "Digital Twin 仅支持 X2-M(x2_m) Cache。"));
            return db;
        }

        private static string RequireTwinKey(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0)
                throw new PortalInputException(Msg("설비 Tag 또는 건설코드를 입력하세요.", "请输入设备 Tag 或建设代码。"));
            if (key.Length > 200)
                throw new PortalInputException(Msg("키가 너무 깁니다.", "关键字过长。"));
            return key;
        }

        private void EnsureCacheReady(string db)
        {
            if (HasRunningJob)
                throw new PortalBusyException(Msg(
                    "다른 작업이 실행 중입니다. 끝난 뒤 다시 시도하세요.",
                    "另有作业正在运行。请结束后再试。"));

            string block = FreshnessBlock(db);
            if (block != null)
                throw new InvalidOperationException(block);

            DateTime savedAt;
            int version;
            string source;
            if (!CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source))
                throw new InvalidOperationException(Msg("Cache 시각을 읽지 못했습니다: ", "无法读取Cache时间: ") + db);

            bool same = string.Equals(_loadedDb, db, StringComparison.OrdinalIgnoreCase)
                && _services.CacheManager.IsInitialized
                && _loadedSavedAt == savedAt;
            if (same)
                return;

            var loaded = _services.GraphLoader.LoadGraphDataAsync(db, null).GetAwaiter().GetResult();
            if (loaded.Nodes == null)
                throw new InvalidOperationException(Msg(
                    db + " Cache를 읽지 못했습니다. Admin Cache 갱신 여부를 확인하세요.",
                    "未能读取 " + db + " Cache。请确认 Admin 是否已更新Cache。"));

            var utMaps = _services.GraphLoader.LoadUtMapping();
            var nodes = loaded.Nodes;
            var pocs = loaded.Pocs;
            var pipes = loaded.Pipes;
            var takeoffs = loaded.Takeoffs;
            var dyn = loaded.HookupNumbers;
            var spaces = loaded.Spaces;
            var utCompat = loaded.UtilityCompatible;
            loaded = default;
            _services.CacheManager.Initialize(
                db, nodes, pocs, pipes, takeoffs, dyn, utMaps, buildReverseGraphIndex: false, progress: null);
            _services.CacheManager.SetSpaces(spaces);
            _services.CacheManager.SetUtilityCompatible(utCompat);
            _services.CacheManager.BuildReverseIndexAfterInputsReleased(null);
            _loadedDb = db;
            _loadedSavedAt = savedAt;
            Log.Information("[Web] spare cache ready {Db} savedAt={SavedAt:yyyy-MM-dd HH:mm} v{Version}", db, savedAt, version);
        }

        private void RunDemolition(JobRecord job, List<DemolitionInputRow> rows)
        {
            var valid = rows.Where(r => r.IsValid).ToList();
            string previousLanguage = DemolitionUiText.ActiveLanguage;
            DemolitionUiText.ActiveLanguage = WebLocalStore.Pick("ko", "zh");
            try
            {
                var progress = new Progress<DemolitionJobProgress>(p => ApplyDemolitionProgress(job, p, rows));
                var result = new DemolitionInspectionJob()
                    .RunAsync(valid, progress, job.CancelSource.Token)
                    .GetAwaiter()
                    .GetResult();
                if (result == null || !result.Success)
                    throw new InvalidOperationException(result == null
                        ? Msg("철거 검수 결과가 없습니다.", "没有拆除检查结果。")
                        : (result.ErrorMessage ?? Msg("철거 검수 실패", "拆除检查失败")));

                string dir = JobDirectory(job);
                string path = Path.Combine(dir, "Demolition.xlsx");
                var exported = DemolitionExcelExporter.Export(path, result);
                if (exported == null || !exported.Success)
                    throw new InvalidOperationException(exported == null
                        ? Msg("Excel 저장 실패", "Excel 保存失败")
                        : (exported.ErrorMessage ?? Msg("Excel 저장 실패", "Excel 保存失败")));

                string htmlPath = Path.Combine(dir, "Demolition.html");
                DemolitionHtmlSummaryWriter.Write(htmlPath, result);

                var table = new List<string[]>();
                var src = result.SummaryRows ?? new List<object[]>();
                int take = Math.Min(src.Count, MaxSummaryRows + 1);
                for (int i = 0; i < take; i++)
                {
                    var cells = src[i] ?? new object[0];
                    table.Add(cells.Select(c => c == null ? "" : Convert.ToString(c)).ToArray());
                }

                int[] totals = new int[EqpSheetCounter.SheetCount];
                if (result.SummaryCounter != null)
                {
                    for (int i = 0; i < totals.Length; i++)
                        totals[i] = result.SummaryCounter.TotalForSheet(i);
                }

                lock (_gate)
                {
                    job.ExcelPath = exported.OutputPath;
                    job.HtmlPath = htmlPath;
                    job.ResultCount = result.EqpAttempted;
                    job.Warnings.AddRange(result.Warnings ?? new List<string>());
                    if (src.Count > MaxSummaryRows + 1)
                    {
                        job.SummaryTruncated = true;
                        job.Warnings.Add(Msg(
                            "종합 표는 화면에서 " + MaxSummaryRows + "행까지 보여 줍니다. 전체는 Excel과 HTML에 있습니다.",
                            "综合表在画面上最多显示 " + MaxSummaryRows + " 行。完整内容在 Excel 和 HTML 中。"));
                    }
                    job.SummaryTable = table;
                    job.SheetNames = EqpSheetCounter.DetailSheetNames.ToArray();
                    job.SheetTotals = totals;
                    job.EqpTraced = result.EqpTraced;
                    job.EqpMissing = result.EqpMissingTag;
                    job.EqpNoResult = result.EqpNoResult;
                    job.EqpErrorCount = result.EqpError;
                    job.ElapsedSeconds = Math.Round(result.Elapsed.TotalSeconds, 1);
                    job.InputRows = SnapshotRows(rows);
                    job.Percent = 100;
                    job.EtaSeconds = 0;
                    job.State = "done";
                    job.Message = Msg(
                        "철거 검수 완료. 설비 " + result.EqpAttempted + "건",
                        "拆除检查完成。设备 " + result.EqpAttempted + " 台");
                }
                RememberInspection(
                    "demolition",
                    job.Db,
                    rows.Where(r => r != null && r.IsValid).Select(r => r.EqpId),
                    rows.Where(r => r != null && r.IsValid && !string.IsNullOrWhiteSpace(r.EqpId))
                        .GroupBy(r => r.EqpId.Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            group => group.Key,
                            group => group.Select(r => r.ConstructionCode)
                                .FirstOrDefault(code => !string.IsNullOrWhiteSpace(code)) ?? "",
                            StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                lock (_gate)
                {
                    job.State = "cancelled";
                    job.Error = null;
                    job.InputRows = SnapshotRows(rows);
                    job.Message = Msg("철거 검수를 취소했습니다.", "已取消拆除检查。");
                }
            }
            catch (Exception ex)
            {
                Fail(job, ex);
                lock (_gate)
                {
                    job.InputRows = SnapshotRows(rows);
                }
            }
            finally
            {
                DemolitionUiText.ActiveLanguage = previousLanguage;
            }
        }

        private void ApplyDemolitionProgress(JobRecord job, DemolitionJobProgress progress, List<DemolitionInputRow> rows)
        {
            if (progress == null)
                return;
            var snap = SnapshotRows(rows);
            lock (_gate)
            {
                job.Percent = progress.Percent;
                if (!string.IsNullOrEmpty(progress.Message))
                    job.Message = progress.Message;
                job.EtaSeconds = progress.EtaSeconds;
                job.LinesDone = progress.LinesDone;
                job.LinesTotal = progress.LinesTotal;
                job.EqpDone = progress.EqpDone;
                job.EqpTotal = progress.EqpTotal;
                job.InputRows = snap;
            }
        }

        private void RunNozzle(JobRecord job, List<NozzleTraceInputRow> rows)
        {
            try
            {
                var token = TokenOf(job);
                var progress = new Progress<NozzleTraceJobProgress>(p =>
                {
                    if (p == null) return;
                    job.Percent = (int)Math.Round(Math.Max(0, Math.Min(1, p.Fraction)) * 100);
                    job.Message = p.Message;
                });
                var result = new NozzleTraceJob().RunAsync(rows, progress, token).GetAwaiter().GetResult();
                if (result == null)
                    throw new InvalidOperationException(Msg("노즐 추적 결과가 없습니다.", "没有 Nozzle Trace 结果。"));
                if (!result.Success && string.IsNullOrEmpty(result.OutputExcelPath))
                    throw new InvalidOperationException(result.ErrorMessage ?? Msg("노즐 추적 실패", "Nozzle Trace 失败"));

                string excel = result.OutputExcelPath;
                if (!string.IsNullOrEmpty(excel) && File.Exists(excel))
                {
                    string dest = Path.Combine(JobDirectory(job), Path.GetFileName(excel));
                    if (!string.Equals(Path.GetFullPath(excel), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                        File.Copy(excel, dest, true);
                    excel = dest;
                }

                var nozzleRows = BuildNozzleRows(rows, result);
                lock (_gate)
                {
                    job.ExcelPath = excel;
                    job.ResultCount = result.TracePathCount;
                    job.NozzleRows = nozzleRows;
                    job.Warnings.AddRange(result.Warnings ?? new List<string>());
                    job.Percent = 100;
                    job.State = result.Success ? "done" : "error";
                    job.Message = result.Success
                        ? Msg(
                            "노즐 추적 완료. 경로 " + result.TracePathCount + "건",
                            "Nozzle Trace 完成。路径 " + result.TracePathCount + " 条")
                        : (result.ErrorMessage ?? Msg("노즐 추적 실패", "Nozzle Trace 失败"));
                    job.Error = result.Success ? null : job.Message;
                }
                if (result.Success)
                {
                    RememberInspection(
                        "nozzle",
                        job.Db,
                        rows.Where(r => r != null).Select(r => r.KeyValue));
                }
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                lock (_gate)
                {
                    job.NozzleRows = BuildNozzleRows(rows, null);
                }
                MarkCancelled(job);
            }
            catch (Exception ex)
            {
                Fail(job, ex);
            }
        }

        private static List<DemolitionInputRow> ParseDemolition(string text)
        {
            var rows = new List<DemolitionInputRow>();
            int n = 1;
            bool headerChecked = false;
            foreach (string raw in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                string[] parts = line.IndexOf(',') >= 0 || line.IndexOf('\t') >= 0
                    ? line.Split(new[] { ',', '\t' })
                    : line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                    parts[i] = (parts[i] ?? "").Trim();
                int end = parts.Length;
                while (end > 0 && parts[end - 1].Length == 0)
                    end--;
                if (end != parts.Length)
                {
                    var trimmed = new string[end];
                    Array.Copy(parts, trimmed, end);
                    parts = trimmed;
                }

                if (!headerChecked)
                {
                    headerChecked = true;
                    if (IsDemolitionHeader(parts))
                        continue;
                }

                var row = new DemolitionInputRow
                {
                    RowNumber = n++,
                    TraceStatus = "-"
                };

                if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]))
                {
                    row.SiteRaw = line;
                    row.LoadStatus = "InvalidFormat";
                    rows.Add(row);
                    continue;
                }

                string site = parts[0];
                string eqp = parts[parts.Length - 1];
                string process = parts.Length >= 3 ? parts[1] : "";
                string code = parts.Length >= 4 ? parts[2] : "";
                row.SiteRaw = site;
                row.Process = process;
                row.ConstructionCode = code;
                row.EqpId = eqp;

                string mapped;
                if (string.IsNullOrWhiteSpace(eqp))
                {
                    row.LoadStatus = "InvalidEqpId";
                }
                else if (!SiteLineMapper.TryMap(site, out mapped))
                {
                    row.MappedLine = "";
                    row.LoadStatus = "InvalidSite";
                }
                else
                {
                    row.MappedLine = mapped;
                    row.LoadStatus = "OK";
                    row.TraceStatus = "Pending";
                }

                rows.Add(row);
            }

            EnsureRowCap(rows);
            return rows;
        }

        private static bool IsDemolitionHeader(string[] parts)
        {
            if (parts == null || parts.Length < 2)
                return false;
            string site = NormHeader(parts[0]);
            string eqp = NormHeader(parts[parts.Length - 1]);
            bool siteOk = site == "site" || site == "Line" || site == "line" || site == "db" || site == "project";
            bool eqpOk = eqp == "eqpid" || eqp == "eqp" || eqp == "tag" || eqp == "설비" || eqp == "설비id";
            return siteOk && eqpOk;
        }

        private static string NormHeader(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "";
            return new string(value.Trim().ToLowerInvariant()
                .Where(ch => !char.IsWhiteSpace(ch) && ch != '_' && ch != '-' && ch != ':')
                .ToArray());
        }

        private static void EnsureRowCap(List<DemolitionInputRow> rows)
        {
            if (rows != null && rows.Count > MaxDemolitionRows)
                throw new PortalInputException(Msg(
                    "한 번에 " + MaxDemolitionRows + "행까지입니다. 지금은 " + rows.Count + "행입니다.",
                    "一次最多 " + MaxDemolitionRows + " 行。当前 " + rows.Count + " 行。"));
        }

        private object StoreDraft(List<DemolitionInputRow> rows)
        {
            rows = rows ?? new List<DemolitionInputRow>();
            EnsureRowCap(rows);
            var draft = new DemolitionDraft
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                Rows = rows,
                CreatedUtc = DateTime.UtcNow
            };
            lock (_gate)
            {
                var dead = _drafts.Values
                    .Where(d => d.CreatedUtc < DateTime.UtcNow.AddHours(-2))
                    .Select(d => d.Id)
                    .ToList();
                foreach (string id in dead)
                    _drafts.Remove(id);
                _drafts[draft.Id] = draft;
            }
            return DescribeDraft(draft);
        }

        private List<DemolitionInputRow> CopyDraft(string id)
        {
            lock (_gate)
            {
                DemolitionDraft draft;
                if (!_drafts.TryGetValue(id, out draft))
                    throw new PortalInputException(Msg(
                        "검증 결과가 없습니다. 다시 검증하세요.",
                        "没有验证结果。请重新验证。"));
                return draft.Rows.ToList();
            }
        }

        private static object DescribeDraft(DemolitionDraft draft)
        {
            var rows = draft.Rows ?? new List<DemolitionInputRow>();
            var valid = rows.Where(r => r.IsValid).ToList();
            int distinct = valid
                .Select(r => ((r.MappedLine ?? "") + "|" + (r.EqpId ?? "")).ToUpperInvariant())
                .Distinct()
                .Count();
            var byLine = valid
                .GroupBy(r => r.MappedLine ?? "", StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    line = g.Key,
                    count = g.Select(x => x.EqpId).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                })
                .ToList();

            return new
            {
                draftId = draft.Id,
                total = rows.Count,
                valid = valid.Count,
                invalid = rows.Count - valid.Count,
                distinctEqp = distinct,
                byLine,
                caches = byLine.Select(x => CacheInfo(x.line)).ToList(),
                rows = rows.Select(ToRowView).ToList()
            };
        }

        private static object CacheInfo(string db)
        {
            DateTime savedAt;
            int version;
            string source;
            bool found = CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source);
            double age = found ? (DateTime.Now - savedAt).TotalHours : -1;
            return new
            {
                db,
                found,
                savedAt = found ? savedAt.ToString("yyyy-MM-dd HH:mm") : null,
                ageHours = found ? Math.Round(age, 1) : (double?)null,
                allowed = found && age <= GlobalConfig.CacheMaxAgeHours
            };
        }

        private static DemolitionInputRow CloneRow(DemolitionInputRow row)
        {
            return new DemolitionInputRow
            {
                RowNumber = row.RowNumber,
                SiteRaw = row.SiteRaw,
                MappedLine = row.MappedLine,
                Process = row.Process,
                ConstructionCode = row.ConstructionCode,
                EqpId = row.EqpId,
                LoadStatus = row.LoadStatus,
                TraceStatus = row.IsValid ? "Pending" : (row.TraceStatus ?? "-")
            };
        }

        private static List<DemolitionRowView> SnapshotRows(List<DemolitionInputRow> rows)
        {
            return (rows ?? new List<DemolitionInputRow>()).Select(ToRowView).ToList();
        }

        private static DemolitionRowView ToRowView(DemolitionInputRow row)
        {
            return new DemolitionRowView
            {
                Row = row.RowNumber,
                Site = row.SiteRaw ?? "",
                Line = row.MappedLine ?? "",
                Process = row.Process ?? "",
                Code = row.ConstructionCode ?? "",
                Eqp = row.EqpId ?? "",
                Load = row.LoadStatus ?? "",
                Trace = row.TraceStatus ?? "",
                Valid = row.IsValid,
                Reason = RowReason(row)
            };
        }

        private static bool IsCancelled(Exception ex)
        {
            if (ex is OperationCanceledException)
                return true;
            var agg = ex as AggregateException;
            if (agg == null)
                return false;
            var flat = agg.Flatten().InnerExceptions;
            return flat.Count > 0 && flat.All(e => e is OperationCanceledException);
        }

        private static NozzleLookupKeyKind ParseNozzleKind(string keyKind)
        {
            string key = (keyKind ?? "").Trim();
            if (string.Equals(key, "instance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "InstanceNumericId", StringComparison.OrdinalIgnoreCase))
                return NozzleLookupKeyKind.InstanceNumericId;
            if (string.Equals(key, "guid", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "NodeGuid", StringComparison.OrdinalIgnoreCase))
                return NozzleLookupKeyKind.NodeGuid;
            return NozzleLookupKeyKind.BimId;
        }

        private JobRecord BeginJob(string kind, string db, string title)
        {
            lock (_gate)
            {
                DropOldJobs();
                if (_jobs.Values.Any(j => j.State == "running"))
                    throw new PortalBusyException(Msg(
                        "이미 실행 중인 작업이 있습니다. 끝난 뒤, 또는 취소 뒤에 다시 실행하세요.",
                        "已有作业在运行。请等待结束，或取消后再执行。"));

                var job = new JobRecord
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                    Kind = kind,
                    Db = db,
                    Title = title,
                    State = "running",
                    Percent = 1,
                    Message = Msg("시작", "开始"),
                    CreatedUtc = DateTime.UtcNow,
                    CancelSource = new CancellationTokenSource()
                };
                _jobs[job.Id] = job;
                return job;
            }
        }

        private void Fail(JobRecord job, Exception ex)
        {
            Log.Error(ex, "[Web] job {Id} failed", job.Id);
            lock (_gate)
            {
                job.State = "error";
                job.Percent = 100;
                job.Error = ex.Message;
                job.Message = ex.Message;
            }
        }

        private void DropOldJobs()
        {
            var dead = _jobs.Values
                .Where(j => j.State != "running" && j.CreatedUtc < DateTime.UtcNow.AddHours(-12))
                .Select(j => j.Id)
                .ToList();
            foreach (string id in dead)
                _jobs.Remove(id);
        }

        private static string UniqueFileName(string dir, string name, string ext)
        {
            string candidate = name + ext;
            int n = 2;
            while (File.Exists(Path.Combine(dir, candidate)))
                candidate = name + "_" + (n++) + ext;
            return candidate;
        }

        private static string ZipOutputFolder(string dir, string db)
        {
            var files = new List<string>();
            foreach (string file in Directory.EnumerateFiles(dir, "*.xlsx"))
                files.Add(file);
            if (files.Count == 0)
                return null;
            string zipPath = Path.Combine(dir, SafeFile(db + "_batch_" + DateTime.Now.ToString("yyyyMMdd_HHmmss")) + ".zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (string file in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    zip.CreateEntryFromFile(
                        file,
                        Path.GetFileName(file),
                        System.IO.Compression.CompressionLevel.Fastest);
            }
            return zipPath;
        }

        private static string JobDirectory(JobRecord job)
        {
            string path = Path.Combine(WorkRoot, "jobs", job.Id);
            Directory.CreateDirectory(path);
            return path;
        }

        private static string RequireDb(string db)
        {
            db = (db ?? "").Trim();
            bool known = GlobalConfig.TargetDatabases.Any(d => string.Equals(d, db, StringComparison.OrdinalIgnoreCase));
            if (!known)
                throw new PortalInputException(Msg("대상 Line이 아닙니다: ", "不是目标Line: ") + db);
            string block = FreshnessBlock(db);
            if (block != null)
                throw new PortalInputException(block);
            return db;
        }

        /// <summary>Hitmap만 x2_m(DDW). Matching은 모든 TargetDatabases(S5D x1/x2 포함).</summary>
        private static string RequireHitmapDb(string db)
        {
            db = RequireDb(db);
            if (!string.Equals(db, "x2_m", StringComparison.OrdinalIgnoreCase))
                throw new PortalInputException(Msg(
                    "Spare Nozzle Hitmap은 X2-M(x2_m) Cache만 지원합니다.",
                    "Spare Nozzle Hitmap 仅支持 X2-M(x2_m) Cache。"));
            return db;
        }

        /// <summary>Nozzle Matching용. x1/x2/x2_2/x2_m.</summary>
        private static string RequireMatchingDb(string db)
        {
            return RequireDb(db);
        }

        [Obsolete("Use RequireHitmapDb or RequireMatchingDb")]
        private static string RequireSpareDb(string db)
        {
            return RequireHitmapDb(db);
        }

        private static string FreshnessBlock(string db)
        {
            DateTime savedAt;
            int version;
            string source;
            if (!CacheFreshnessGuard.TryGetSavedAt(db, out savedAt, out version, out source))
                return Msg(
                    db + " Cache가 없습니다. Admin이 Cache를 만든 뒤 다시 실행하세요. 경로: " + GlobalConfig.GetCacheDirectory(db),
                    db + " 没有Cache。请让 Admin 生成Cache后再执行。路径: " + GlobalConfig.GetCacheDirectory(db));

            double age = (DateTime.Now - savedAt).TotalHours;
            if (age > GlobalConfig.CacheMaxAgeHours)
                return Msg(
                    db + " Cache가 " + age.ToString("F1") + "시간 전 것입니다. 허용 " + GlobalConfig.CacheMaxAgeHours.ToString("0") + "시간. Admin CacheOnly 또는 Full 이후 다시 실행하세요.",
                    db + " Cache是 " + age.ToString("F1") + " 小时前的。允许 " + GlobalConfig.CacheMaxAgeHours.ToString("0") + " 小时。请在 Admin CacheOnly 或 Full 之后再执行。");
            return null;
        }

        private static List<string> SplitTags(string text)
        {
            return (text ?? "")
                .Split(new[] { ',', '\r', '\n', ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => t.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string Msg(string korean, string chinese)
        {
            return WebLocalStore.Pick(korean, chinese);
        }

        private static string SharedFolderError(string code)
        {
            if (code == "timeout") return Msg("응답이 없습니다.", "无响应");
            if (code == "missing") return Msg("폴더가 없습니다.", "文件夹不存在");
            if (code == "failed") return Msg("확인할 수 없습니다.", "无法确认");
            return code ?? "";
        }

        private static CancellationToken TokenOf(JobRecord job)
        {
            return job != null && job.CancelSource != null
                ? job.CancelSource.Token
                : CancellationToken.None;
        }

        private void MarkCancelled(JobRecord job)
        {
            lock (_gate)
            {
                job.State = "cancelled";
                job.Error = null;
                job.Message = Msg("작업을 취소했습니다.", "已取消作业。");
            }
        }

        private static string IssueCapWarning()
        {
            return Msg(
                "실패 사유는 화면에서 " + MaxIssueRows + "건까지입니다. 전체는 Excel에 있습니다.",
                "画面上最多显示 " + MaxIssueRows + " 条失败原因。完整内容在 Excel 中。");
        }

        private static string TrimText(string value, int max)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= max)
                return value ?? "";
            return value.Substring(0, max);
        }

        private static void AppendIssues(IEnumerable<TraceResult> results, List<TraceIssueView> sink, ref bool truncated)
        {
            if (results == null || sink == null || truncated)
                return;
            foreach (TraceResult result in results)
            {
                if (result == null)
                    continue;
                bool failed = result.FailCount > 0
                    || (result.IssueList != null && result.IssueList.Count > 0);
                if (!failed)
                    continue;
                if (sink.Count >= MaxIssueRows)
                {
                    truncated = true;
                    return;
                }

                string issues = "";
                if (result.IssueList != null)
                {
                    issues = string.Join(", ", result.IssueList.Where(s => !string.IsNullOrWhiteSpace(s)).Take(12));
                    issues = TrimText(issues, 400);
                }

                sink.Add(new TraceIssueView
                {
                    Tag = result.StartEquipmentTag ?? "",
                    Status = result.STATUS ?? "",
                    Poc = result.StartPocId == Guid.Empty ? "" : result.StartPocId.ToString(),
                    Issues = issues,
                    Feedback = TrimText(result.feedback, 240)
                });
            }
        }

        private static List<NozzleRowView> BuildNozzleRows(List<NozzleTraceInputRow> rows, NozzleTraceJobResult result)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (result != null && result.Runs != null)
            {
                foreach (var run in result.Runs)
                {
                    string key = run == null || run.Input == null ? "" : (run.Input.KeyValue ?? "");
                    if (key.Length == 0)
                        continue;
                    int add = run.Traces == null ? 0 : run.Traces.Count;
                    int cur;
                    counts.TryGetValue(key, out cur);
                    counts[key] = cur + add;
                }
            }

            var list = new List<NozzleRowView>();
            foreach (var row in rows ?? new List<NozzleTraceInputRow>())
            {
                if (row == null)
                    continue;
                int paths;
                counts.TryGetValue(row.KeyValue ?? "", out paths);
                list.Add(new NozzleRowView
                {
                    Kind = row.KeyKind.ToString(),
                    Key = row.KeyValue ?? "",
                    Status = row.TraceStatus ?? "",
                    Paths = paths
                });
            }
            return list;
        }

        private static string RowReason(DemolitionInputRow row)
        {
            if (row == null)
                return "";
            switch (row.LoadStatus ?? "")
            {
                case "InvalidFormat":
                    return Msg("형식 오류. Site와 EQPID가 필요합니다.", "格式错误。需要 Site 和 EQPID。");
                case "InvalidEqpId":
                    return Msg("EQPID가 비어 있습니다.", "EQPID 为空。");
                case "InvalidSite":
                    return Msg("Site를 Line으로 맞출 수 없습니다.", "无法把 Site 对应到Line。");
            }

            string trace = row.TraceStatus ?? "";
            if (trace.Length == 0 || trace == "-" || trace == "Pending" || trace == "Traced")
                return "";
            return trace;
        }

        private static string SafeFile(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            if (name.Length > 80)
                name = name.Substring(0, 80);
            return name;
        }

        private string TraceExcelFileName(string db, string tag)
        {
            string prefix;
            if (string.Equals(db, "x1", StringComparison.OrdinalIgnoreCase))
                prefix = "S5D_X1";
            else if (string.Equals(db, "x2", StringComparison.OrdinalIgnoreCase))
                prefix = "S5D_X2_PH1";
            else if (string.Equals(db, "x2_2", StringComparison.OrdinalIgnoreCase))
                prefix = "S5D_X2_PH2";
            else
                prefix = db ?? "";

            string user = CurrentUser();
            if (string.IsNullOrWhiteSpace(user))
                user = "USER";
            string stamp = DateTime.Now.ToString("yyMMdd_HHmmss");
            return prefix
                + "_" + SafeFilePart(tag, 24)
                + "_" + SafeFilePart(user, 20)
                + "_" + stamp
                + ".xlsx";
        }

        private static string SafeFilePart(string value, int maxLength)
        {
            string text = (value ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                text = text.Replace(c, '_');
            if (text.Length > maxLength)
                text = text.Substring(0, maxLength);
            return text.Length == 0 ? "-" : text;
        }
    }

    internal sealed class JobRecord
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Db { get; set; }
        public string Title { get; set; }
        private string _state;
        public string State
        {
            get { return _state; }
            set
            {
                _state = value;
                if (value != "running" && EndedUtc == null)
                    EndedUtc = DateTime.UtcNow;
            }
        }
        public DateTime? EndedUtc { get; set; }
        public int Percent { get; set; }
        public int CreepTo { get; set; }
        public string Stage { get; set; }
        public int ItemsDone { get; set; }
        public int ItemsTotal { get; set; }
        public string CurrentItem { get; set; }
        public string Message { get; set; }
        public string Error { get; set; }
        public int ResultCount { get; set; }
        public string ExcelPath { get; set; }
        public string ZipPath { get; set; }
        public string HtmlPath { get; set; }
        public bool WriteHtml { get; set; }
        public bool WritePipe { get; set; }
        public bool WriteBom { get; set; } = true;
        /// <summary>Pipe Trace 조회 키가 건설코드일 때 true.</summary>
        public bool ByConstructionCode { get; set; }
        public List<EqCodeSheet.BatchUploadRow> UploadRows { get; set; }
        public string OutputDirectory { get; set; }
        public DateTime CreatedUtc { get; set; }
        public int? EtaSeconds { get; set; }
        public int LinesDone { get; set; }
        public int LinesTotal { get; set; }
        public int EqpDone { get; set; }
        public int EqpTotal { get; set; }
        public int EqpTraced { get; set; }
        public int EqpMissing { get; set; }
        public int EqpNoResult { get; set; }
        public int EqpErrorCount { get; set; }
        public double ElapsedSeconds { get; set; }
        public bool SummaryTruncated { get; set; }
        public string[] SheetNames { get; set; }
        public int[] SheetTotals { get; set; }
        public List<string[]> SummaryTable { get; set; }
        public List<DemolitionRowView> InputRows { get; set; }
        public CancellationTokenSource CancelSource { get; set; }
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Preview { get; } = new List<string>();
        public List<EquipmentTraceSummary> Summaries { get; set; } = new List<EquipmentTraceSummary>();
        /// <summary>저장 시 설비별 개별 Excel을 다시 쓰기 위한 Trace 상세(미배치·미설계 포함 가능).</summary>
        public List<TraceResult> DetailResults { get; set; } = new List<TraceResult>();
        public List<TraceIssueView> Issues { get; set; } = new List<TraceIssueView>();
        public bool IssuesTruncated { get; set; }
        public List<NozzleRowView> NozzleRows { get; set; } = new List<NozzleRowView>();
    }

    internal sealed class DemolitionDraft
    {
        public string Id { get; set; }
        public List<DemolitionInputRow> Rows { get; set; }
        public DateTime CreatedUtc { get; set; }
    }

    internal sealed class DemolitionRowView
    {
        [JsonProperty("row")] public int Row { get; set; }
        [JsonProperty("site")] public string Site { get; set; }
        [JsonProperty("line")] public string Line { get; set; }
        [JsonProperty("process")] public string Process { get; set; }
        [JsonProperty("code")] public string Code { get; set; }
        [JsonProperty("eqp")] public string Eqp { get; set; }
        [JsonProperty("load")] public string Load { get; set; }
        [JsonProperty("trace")] public string Trace { get; set; }
        [JsonProperty("valid")] public bool Valid { get; set; }
        [JsonProperty("reason")] public string Reason { get; set; }
    }

    internal sealed class TraceIssueView
    {
        [JsonProperty("tag")] public string Tag { get; set; }
        [JsonProperty("status")] public string Status { get; set; }
        [JsonProperty("poc")] public string Poc { get; set; }
        [JsonProperty("issues")] public string Issues { get; set; }
        [JsonProperty("feedback")] public string Feedback { get; set; }
    }

    internal sealed class NozzleRowView
    {
        [JsonProperty("kind")] public string Kind { get; set; }
        [JsonProperty("key")] public string Key { get; set; }
        [JsonProperty("status")] public string Status { get; set; }
        [JsonProperty("paths")] public int Paths { get; set; }
    }

    internal sealed class PortalInputException : Exception
    {
        public PortalInputException(string message) : base(message) { }
    }

    internal sealed class PortalForbiddenException : Exception
    {
        public PortalForbiddenException(string message) : base(message) { }
    }

    internal sealed class PortalBusyException : Exception
    {
        public PortalBusyException(string message) : base(message) { }
    }
}
