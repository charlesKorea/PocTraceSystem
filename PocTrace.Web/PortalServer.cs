using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PocTrace.Demolition;

namespace PocTrace.Web
{
    /// <summary>
    /// 127.0.0.1 에서만 받는다. 브라우저와 이 프로그램은 같은 SVDI 세션 안에 있다.
    /// </summary>
    internal sealed class PortalServer
    {
        private readonly PortalService _portal;
        private readonly string _wwwroot;
        private HttpListener _listener;
        private string _prefix;
        private ManualResetEvent _stop;

        public BrowserWatch Watch { get; set; }

        public PortalServer(PortalService portal)
        {
            _portal = portal;
            _wwwroot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
        }

        public string Start(string host, int preferredPort)
        {
            host = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
            Exception last = null;
            for (int port = preferredPort; port < preferredPort + 20; port++)
            {
                var listener = new HttpListener();
                string prefix = "http://" + host + ":" + port + "/";
                listener.Prefixes.Add(prefix);
                try
                {
                    listener.Start();
                    _listener = listener;
                    _prefix = prefix;
                    return prefix;
                }
                catch (Exception ex)
                {
                    last = ex;
                    listener.Close();
                }
            }

            throw new InvalidOperationException(
                "웹 포트를 열지 못했습니다. " + preferredPort + "부터 20개를 시도했습니다. " + (last == null ? "" : last.Message),
                last);
        }

        public void RunUntilEnter()
        {
            var stop = new ManualResetEvent(false);
            _stop = stop;
            var thread = new Thread(Loop) { IsBackground = true, Name = "PocTrace.Web" };
            thread.Start();
            Console.WriteLine("종료하려면 Enter.");
            var reader = new Thread(() =>
            {
                try { Console.ReadLine(); }
                catch { /* 콘솔이 없으면 바로 끝낸다 */ }
                stop.Set();
            }) { IsBackground = true, Name = "PocTrace.Web.Console" };
            reader.Start();
            stop.WaitOne();
            try { _listener.Stop(); } catch { /* shutting down */ }
        }

        public void RequestStop()
        {
            ManualResetEvent stop = _stop;
            if (stop != null)
                stop.Set();
        }

        private void Loop()
        {
            while (_listener != null && _listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        Handle(context);
                    }
                    catch (Exception ex)
                    {
                        WriteRaw(context, 500, "{\"error\":" + Quote(ex.Message) + "}");
                    }
                });
            }
        }

        private void Handle(HttpListenerContext context)
        {
            try
            {
                string path = context.Request.Url.AbsolutePath.TrimEnd('/');
                if (path.Length == 0)
                    path = "/";
                string method = context.Request.HttpMethod.ToUpperInvariant();

                if (method == "GET" && (path == "/" || path == "/index.html"))
                {
                    WriteFile(context, Path.Combine(_wwwroot, "index.html"), "text/html; charset=utf-8");
                    return;
                }

                if (method == "GET" && path == "/history.html")
                {
                    WriteFile(context, Path.Combine(_wwwroot, "history.html"), "text/html; charset=utf-8");
                    return;
                }

                string assetPath;
                string assetType;
                if (method == "GET" && (TryUiAsset(path, out assetPath, out assetType)
                    || TryFontAsset(path, out assetPath, out assetType)))
                {
                    WriteFile(context, assetPath, assetType);
                    return;
                }

                if (method == "GET" && path == "/api/license")
                {
                    WriteJson(context, 200, _portal.GetLicenseView());
                    return;
                }

                if (method == "POST" && (path == "/api/heartbeat" || path == "/api/bye"))
                {
                    string clientId = (context.Request.QueryString["id"] ?? "").Trim();
                    if (clientId.Length > 64)
                        clientId = clientId.Substring(0, 64);
                    if (Watch != null)
                    {
                        if (path == "/api/heartbeat") Watch.Touch(clientId);
                        else Watch.Bye(clientId);
                    }
                    WriteJson(context, 200, new { ok = true, busy = _portal.HasRunningJob });
                    return;
                }

                if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                {
                    if (!_portal.HasLicense)
                    {
                        WriteJson(context, 403, Err("라이선스가 없습니다.", "没有许可证。"));
                        return;
                    }

                    bool extraTool = path.StartsWith("/api/demolition", StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith("/api/nozzle-traces", StringComparison.OrdinalIgnoreCase);
                    if (extraTool && !_portal.CanUseExtraTools)
                    {
                        WriteJson(context, 403, Err(
                            "철거검수와 노즐추적은 2차 권한에서 사용할 수 없습니다.",
                            "拆除检验和 Nozzle Trace 不能在二次权限下使用。"));
                        return;
                    }

                    bool adminOnly = path.StartsWith("/api/spare", StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith("/api/twin", StringComparison.OrdinalIgnoreCase);
                    if (adminOnly && !_portal.IsAdmin)
                    {
                        WriteJson(context, 403, Err(
                            "노즐 분석과 Digital Twin은 Admin 권한만 사용할 수 있습니다.",
                            "喷嘴分析和 Digital Twin 仅 Admin 权限可用。"));
                        return;
                    }
                }

                if (method == "GET" && path == "/api/lines")
                {
                    WriteJson(context, 200, _portal.GetLines());
                    return;
                }

                if (method == "GET" && path == "/api/prefs")
                {
                    WriteJson(context, 200, _portal.GetPrefs());
                    return;
                }

                if (method == "POST" && path == "/api/prefs")
                {
                    var body = ReadJson(context.Request);
                    _portal.SavePrefs(Value(body, "lang"), Value(body, "theme"));
                    WriteJson(context, 200, _portal.GetPrefs());
                    return;
                }

                if (method == "GET" && path == "/api/history")
                {
                    WriteJson(context, 200, _portal.GetHistory(ParseHistoryQuery(context.Request)));
                    return;
                }

                if (method == "POST" && path == "/api/history/delete")
                {
                    if (!_portal.IsAdmin)
                        throw new PortalForbiddenException(WebLocalStore.Pick("Admin 권한이 있어야 기록을 지울 수 있습니다.", "只有 Admin 权限可以删除记录。"));
                    if (context.Request.Headers["X-PocTrace"] != "1")
                        throw new PortalInputException(WebLocalStore.Pick("요청이 올바르지 않습니다.", "请求无效。"));
                    var body = ReadJson(context.Request);
                    var items = new System.Collections.Generic.List<HistoryKey>();
                    var array = body["items"] as JArray;
                    if (array != null)
                    {
                        foreach (JToken token in array)
                        {
                            var row = token as JObject;
                            if (row == null)
                                continue;
                            items.Add(new HistoryKey
                            {
                                At = Value(row, "at"),
                                UserName = Value(row, "userName"),
                                Method = Value(row, "method"),
                                Line = Value(row, "line"),
                                Target = Value(row, "target")
                            });
                        }
                    }
                    int count = _portal.DeleteHistory(items);
                    WriteJson(context, 200, new { deleted = count });
                    return;
                }

                if (method == "GET" && path == "/api/history/excel")
                {
                    bool zh = string.Equals(context.Request.QueryString["lang"], "zh", StringComparison.OrdinalIgnoreCase);
                    byte[] book = _portal.BuildHistoryExcel(ParseHistoryQuery(context.Request), zh);
                    WriteBytes(
                        context,
                        book,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "PocTrace_history_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx");
                    return;
                }

                if (method == "POST" && path == "/api/batches/preview")
                {
                    if (!IsMultipart(context.Request))
                        throw new PortalInputException(WebLocalStore.Pick("Excel 파일을 올려 주세요.", "请上传 Excel 文件。"));
                    string uploadName;
                    byte[] upload = ReadUpload(context.Request, out uploadName);
                    WriteJson(context, 200, _portal.PreviewBatchUpload(upload, uploadName));
                    return;
                }

                if (method == "POST" && path == "/api/chat")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.AnswerChat(
                        Value(body, "text"),
                        Value(body, "lang"),
                        Value(body, "jobId"),
                        Value(body, "lastTag"),
                        StringList(body, "lastList")));
                    return;
                }

                if (method == "POST" && path == "/api/cache")
                {
                    var body = ReadJson(context.Request);
                    string id = _portal.StartCacheLoad(Value(body, "db"));
                    WriteJson(context, 202, new { jobId = id });
                    return;
                }

                if (method == "POST" && path == "/api/traces")
                {
                    var body = ReadJson(context.Request);
                    string id = _portal.StartTrace(
                        Value(body, "db"),
                        Value(body, "tag"),
                        Flag(body, "html"),
                        Flag(body, "pipe"),
                        Flag(body, "bom", true),
                        Value(body, "lookupKind"));
                    WriteJson(context, 202, new { jobId = id });
                    return;
                }

                if (method == "POST" && path == "/api/batches")
                {
                    var body = ReadJson(context.Request);
                    string id = _portal.StartBatch(
                        Value(body, "db"),
                        Value(body, "text"),
                        Flag(body, "html"),
                        Flag(body, "pipe"),
                        body["rows"],
                        Flag(body, "bom", true),
                        Value(body, "lookupKind"));
                    WriteJson(context, 202, new { jobId = id });
                    return;
                }

                if (method == "POST" && path == "/api/demolition/preview")
                {
                    object draft;
                    if (IsMultipart(context.Request))
                    {
                        string uploadName;
                        byte[] upload = ReadUpload(context.Request, out uploadName);
                        draft = _portal.PreviewDemolitionUpload(upload, uploadName);
                    }
                    else
                    {
                        draft = _portal.PreviewDemolitionText(Value(ReadJson(context.Request), "text"));
                    }
                    WriteJson(context, 200, draft);
                    return;
                }

                if (method == "POST" && path == "/api/demolition")
                {
                    var body = ReadJson(context.Request);
                    string id = _portal.StartDemolition(Value(body, "draftId"), Value(body, "text"));
                    WriteJson(context, 202, new { jobId = id });
                    return;
                }

                if (method == "POST" && path == "/api/nozzle-traces")
                {
                    var body = ReadJson(context.Request);
                    string id = _portal.StartNozzle(Value(body, "db"), Value(body, "keyKind"), Value(body, "text"));
                    WriteJson(context, 202, new { jobId = id });
                    return;
                }

                // Pipe 결과 형상 미리보기 — Admin 불필요, x2_m Cache만 (설계상태 KPI 아님)
                if (method == "POST" && path == "/api/pipe/geometry-preview")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.BuildPipeGeometryPreview(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        (int)Num(body, "maxHops"),
                        (int)Num(body, "maxPipes")));
                    return;
                }

                if (method == "GET" && path == "/api/pipe/eq-template")
                {
                    byte[] bytes = _portal.BuildEqCodeTemplate();
                    WriteBytes(context, bytes,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "x2m-eq-template.xlsx");
                    return;
                }

                if (method == "GET" && path == "/api/shell/save-defaults")
                {
                    WriteJson(context, 200, _portal.GetSaveDefaults());
                    return;
                }

                if (method == "POST" && path == "/api/shell/pick-folder")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.PickSaveFolder(Value(body, "directory")));
                    return;
                }

                if (method == "POST" && path == "/api/shell/open-folder")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.OpenSaveFolder(Value(body, "directory")));
                    return;
                }

                if (method == "POST" && path == "/api/twin/scene")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.BuildTwinScene(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        (int)Num(body, "maxHops"),
                        (int)Num(body, "maxPipes")));
                    return;
                }

                if (method == "POST" && path == "/api/twin/search")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.SearchTwinEquipment(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        (int)Num(body, "limit")));
                    return;
                }

                if (method == "GET" && path == "/api/twin/object")
                {
                    WriteJson(context, 200, _portal.GetTwinObject(
                        context.Request.QueryString["db"],
                        context.Request.QueryString["type"],
                        context.Request.QueryString["id"]));
                    return;
                }

                if (method == "POST" && path == "/api/twin/trace")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.RunTwinTrace(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key")));
                    return;
                }

                if (method == "GET" && path == "/api/twin/spaces")
                {
                    WriteJson(context, 200, _portal.GetTwinSpaces(context.Request.QueryString["db"]));
                    return;
                }

                if (method == "GET" && path == "/api/twin/changes")
                {
                    WriteJson(context, 200, _portal.GetTwinChanges(
                        context.Request.QueryString["db"],
                        context.Request.QueryString["since"],
                        (int)ParseDouble(context.Request.QueryString["limit"], 200)));
                    return;
                }

                if (method == "POST" && path == "/api/twin/review-pack")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.BuildTwinReviewPack(
                        Value(body, "db"),
                        Value(body, "title"),
                        body["scene"],
                        body["trace"],
                        body["notes"]));
                    return;
                }

                if (method == "POST" && path == "/api/spare/match")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.RunSpareMatch(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm")));
                    return;
                }

                if (method == "POST" && path == "/api/spare/what-if")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.RunSpareMatch(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm")));
                    return;
                }

                if (method == "POST" && path == "/api/spare/workbench")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.RunUtilityWorkbench(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm")));
                    return;
                }

                if (method == "POST" && path == "/api/spare/preview")
                {
                    var body = ReadJson(context.Request);
                    WriteJson(context, 200, _portal.PreviewSpareEquipment(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key")));
                    return;
                }

                if (method == "GET" && path == "/api/spare/heatmap")
                {
                    WriteJson(context, 200, _portal.RunSpareHeatmap(
                        context.Request.QueryString["db"],
                        context.Request.QueryString["ut"],
                        context.Request.QueryString["ug"],
                        ParseDouble(context.Request.QueryString["tileMm"], 0)));
                    return;
                }

                if (method == "GET" && path == "/api/spare/meta")
                {
                    WriteJson(context, 200, _portal.GetSpareMeta(context.Request.QueryString["db"]));
                    return;
                }

                if (method == "GET" && path == "/api/spare/heatmap/excel")
                {
                    byte[] heatXlsx = _portal.BuildSpareHeatmapExcel(
                        context.Request.QueryString["db"],
                        context.Request.QueryString["ut"],
                        context.Request.QueryString["ug"],
                        ParseDouble(context.Request.QueryString["tileMm"], 0));
                    WriteBytes(context, heatXlsx,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "SpareNozzleHitmap.xlsx");
                    return;
                }

                if (method == "POST" && path == "/api/spare/workbench/excel")
                {
                    var body = ReadJson(context.Request);
                    byte[] wbXlsx = _portal.BuildWorkbenchExcel(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm"));
                    string code = Value(body, "key") ?? "equip";
                    string user = (_portal.CurrentUser() ?? "user").Replace(" ", "_");
                    string stamp = DateTime.Now.ToString("yyMMdd");
                    WriteBytes(context, wbXlsx,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "nozzle_matching_" + code + "_" + user + "_" + stamp + ".xlsx");
                    return;
                }

                if (method == "POST" && path == "/api/spare/workbench/html")
                {
                    var body = ReadJson(context.Request);
                    string wbHtml = _portal.BuildWorkbenchHtml(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm"));
                    string codeH = Value(body, "key") ?? "equip";
                    string userH = (_portal.CurrentUser() ?? "user").Replace(" ", "_");
                    string stampH = DateTime.Now.ToString("yyMMdd");
                    WriteBytes(context, Encoding.UTF8.GetBytes(wbHtml ?? ""),
                        "text/html; charset=utf-8",
                        "nozzle_matching_" + codeH + "_" + userH + "_" + stampH + ".html");
                    return;
                }

                if (method == "POST" && path == "/api/spare/excel")
                {
                    var body = ReadJson(context.Request);
                    byte[] xlsx = _portal.BuildSpareExcel(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm"));
                    WriteBytes(context, xlsx,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "NozzleMatching.xlsx");
                    return;
                }

                if (method == "POST" && path == "/api/spare/html")
                {
                    var body = ReadJson(context.Request);
                    string html = _portal.BuildSpareHtml(
                        Value(body, "db"),
                        Value(body, "lookupKind"),
                        Value(body, "key"),
                        Num(body, "offsetX"),
                        Num(body, "offsetY"),
                        Num(body, "offsetZ"),
                        Num(body, "radiusMm"));
                    WriteBytes(context, Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8", "SpareNozzle.html");
                    return;
                }

                if (method == "GET" && path == "/api/jobs")
                {
                    WriteJson(context, 200, _portal.ListJobs());
                    return;
                }

                if (path.StartsWith("/api/jobs/", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = path.Substring("/api/jobs/".Length);
                    bool excel = rest.EndsWith("/excel", StringComparison.OrdinalIgnoreCase);
                    bool html = rest.EndsWith("/html", StringComparison.OrdinalIgnoreCase);
                    bool zip = rest.EndsWith("/zip", StringComparison.OrdinalIgnoreCase);
                    bool cancel = rest.EndsWith("/cancel", StringComparison.OrdinalIgnoreCase);
                    bool export = rest.EndsWith("/export", StringComparison.OrdinalIgnoreCase);
                    bool issuesExcel = rest.EndsWith("/issues-excel", StringComparison.OrdinalIgnoreCase);
                    bool equipHtml = rest.EndsWith("/equip-html", StringComparison.OrdinalIgnoreCase);
                    string id = rest;
                    if (excel) id = rest.Substring(0, rest.Length - "/excel".Length);
                    else if (html) id = rest.Substring(0, rest.Length - "/html".Length);
                    else if (zip) id = rest.Substring(0, rest.Length - "/zip".Length);
                    else if (cancel) id = rest.Substring(0, rest.Length - "/cancel".Length);
                    else if (export) id = rest.Substring(0, rest.Length - "/export".Length);
                    else if (issuesExcel) id = rest.Substring(0, rest.Length - "/issues-excel".Length);
                    else if (equipHtml) id = rest.Substring(0, rest.Length - "/equip-html".Length);

                    if (method == "POST" && cancel)
                    {
                        if (_portal.FindJob(id) == null)
                        {
                            WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                            return;
                        }
                        _portal.CancelJob(id);
                        WriteJson(context, 200, new { ok = true });
                        return;
                    }

                    if (method == "POST" && export)
                    {
                        if (_portal.FindJob(id) == null)
                        {
                            WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                            return;
                        }
                        var body = ReadJson(context.Request);
                        bool wantExcel = Flag(body, "excel", true);
                        bool wantHtml = Flag(body, "html", false);
                        WriteJson(context, 200, _portal.ExportJobFiles(
                            id, Value(body, "directory"), wantExcel, wantHtml));
                        return;
                    }

                    if (method == "GET" && issuesExcel)
                    {
                        if (_portal.FindJob(id) == null)
                        {
                            WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                            return;
                        }
                        byte[] issueBytes = _portal.BuildIssueTableExcel(id);
                        WriteBytes(context, issueBytes,
                            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                            "pipe-issues.xlsx");
                        return;
                    }

                    if (method == "GET" && equipHtml)
                    {
                        if (_portal.FindJob(id) == null)
                        {
                            WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                            return;
                        }
                        string tag = context.Request.QueryString["tag"] ?? "";
                        string equipPath = _portal.BuildEquipSketchHtml(id, tag);
                        WriteFile(context, equipPath, "text/html; charset=utf-8", null);
                        return;
                    }

                    if (method != "GET")
                    {
                        WriteJson(context, 404, Err("없는 주소입니다.", "没有这个地址。"));
                        return;
                    }

                    JobRecord job = _portal.FindJob(id);
                    if (job == null)
                    {
                        WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                        return;
                    }

                    if (excel)
                    {
                        if (string.IsNullOrEmpty(job.ExcelPath) || !File.Exists(job.ExcelPath))
                        {
                            WriteJson(context, 404, Err("Excel 파일이 아직 없습니다.", "Excel 文件还不存在。"));
                            return;
                        }

                        WriteFile(context, job.ExcelPath, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                            Path.GetFileName(job.ExcelPath));
                        return;
                    }

                    if (zip)
                    {
                        if (string.IsNullOrEmpty(job.ZipPath) || !File.Exists(job.ZipPath))
                        {
                            WriteJson(context, 404, Err("ZIP 파일이 아직 없습니다.", "ZIP 文件还不存在。"));
                            return;
                        }

                        WriteFile(context, job.ZipPath, "application/zip", Path.GetFileName(job.ZipPath));
                        return;
                    }

                    if (html)
                    {
                        if (string.IsNullOrEmpty(job.HtmlPath) || !File.Exists(job.HtmlPath))
                        {
                            WriteJson(context, 404, Err("HTML 요약이 아직 없습니다.", "HTML 摘要还不存在。"));
                            return;
                        }

                        WriteFile(context, job.HtmlPath, "text/html; charset=utf-8", Path.GetFileName(job.HtmlPath));
                        return;
                    }

                    object view = _portal.ClientView(id);
                    if (view == null)
                    {
                        WriteJson(context, 404, Err("작업을 찾을 수 없습니다.", "找不到作业。"));
                        return;
                    }
                    WriteJson(context, 200, view);
                    return;
                }

                WriteJson(context, 404, Err("없는 주소입니다.", "没有这个地址。"));
            }
            catch (PortalInputException ex)
            {
                WriteJson(context, 400, new { error = ex.Message });
            }
            catch (PortalForbiddenException ex)
            {
                WriteJson(context, 403, new { error = ex.Message });
            }
            catch (PortalBusyException ex)
            {
                WriteJson(context, 409, new { error = ex.Message });
            }
            catch (Exception ex)
            {
                WriteRaw(context, 500, "{\"error\":" + Quote(ex.Message) + "}");
            }
        }

        private static HistoryQuery ParseHistoryQuery(HttpListenerRequest request)
        {
            var query = new HistoryQuery();
            var args = request.QueryString;
            query.User = DecodeHistoryUser(args["user64"], args["user"]);
            query.Method = (args["method"] ?? "").Trim();
            query.Line = (args["line"] ?? "").Trim();
            query.Text = (args["q"] ?? "").Trim();

            DateTime from;
            if (DateTime.TryParseExact(args["from"] ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from))
                query.FromUtc = DateTime.SpecifyKind(from.Date, DateTimeKind.Local).ToUniversalTime();
            DateTime to;
            if (DateTime.TryParseExact(args["to"] ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out to))
                query.ToUtc = DateTime.SpecifyKind(to.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Local).ToUniversalTime();
            return query;
        }

        private static string DecodeHistoryUser(string encoded, string fallback)
        {
            if (string.IsNullOrWhiteSpace(encoded))
                return (fallback ?? "").Trim();
            try
            {
                string text = encoded.Replace('-', '+').Replace('_', '/');
                while (text.Length % 4 != 0)
                    text += "=";
                return Encoding.UTF8.GetString(Convert.FromBase64String(text)).Trim();
            }
            catch (FormatException)
            {
                return (fallback ?? "").Trim();
            }
        }

        private static void WriteBytes(HttpListenerContext context, byte[] bytes, string contentType, string downloadName)
        {
            context.Response.StatusCode = 200;
            context.Response.ContentType = contentType;
            context.Response.ContentLength64 = bytes.Length;
            if (!string.IsNullOrEmpty(downloadName))
                context.Response.AddHeader("Content-Disposition", ContentDisposition(downloadName));
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }

        /// <summary>
        /// .NET Framework 헤더 검사는 문자를 하위 1바이트로 잘라 본다. 한글·중문 이름이 제어 문자로 걸리므로
        /// 헤더에는 ASCII만 넣고 원래 이름은 RFC 5987 filename*로 보낸다.
        /// </summary>
        private static string ContentDisposition(string downloadName)
        {
            var ascii = new StringBuilder(downloadName.Length);
            foreach (char c in downloadName)
                ascii.Append(c >= 0x20 && c < 0x7F && c != '"' && c != '\\' ? c : '_');
            return "attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + Uri.EscapeDataString(downloadName);
        }

        private static object Err(string korean, string chinese)
        {
            return new { error = WebLocalStore.Pick(korean, chinese) };
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }

        private static bool IsMultipart(HttpListenerRequest request)
        {
            string contentType = request.ContentType ?? "";
            return contentType.IndexOf("multipart/form-data", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static byte[] ReadUpload(HttpListenerRequest request, out string fileName)
        {
            const int maxBytes = 8 * 1024 * 1024;
            if (request.ContentLength64 > maxBytes)
                throw new PortalInputException("파일은 8MB까지입니다.");

            byte[] body = ReadBodyLimited(request, maxBytes);
            return ExtractMultipartFile(body, request.ContentType, out fileName);
        }

        private static byte[] ReadBodyLimited(HttpListenerRequest request, int maxBytes)
        {
            using (var stream = new MemoryStream())
            {
                var buffer = new byte[8192];
                int total = 0;
                int read;
                while ((read = request.InputStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                        throw new PortalInputException("파일은 8MB까지입니다.");
                    stream.Write(buffer, 0, read);
                }
                return stream.ToArray();
            }
        }

        private static byte[] ExtractMultipartFile(byte[] body, string contentType, out string fileName)
        {
            fileName = "upload.xlsx";
            var match = Regex.Match(contentType ?? "", "boundary=\"?([^\";]+)\"?", RegexOptions.IgnoreCase);
            if (!match.Success)
                throw new PortalInputException("업로드 형식을 읽지 못했습니다.");

            string boundary = match.Groups[1].Value.Trim();
            byte[] start = Encoding.UTF8.GetBytes("--" + boundary);
            int pos = IndexOf(body, start, 0);
            if (pos < 0)
                throw new PortalInputException("업로드 형식을 읽지 못했습니다.");

            int headerStart = pos + start.Length;
            if (headerStart + 1 < body.Length && body[headerStart] == (byte)'\r' && body[headerStart + 1] == (byte)'\n')
                headerStart += 2;

            byte[] headerSep = Encoding.UTF8.GetBytes("\r\n\r\n");
            int headerEnd = IndexOf(body, headerSep, headerStart);
            if (headerEnd < 0)
                throw new PortalInputException("업로드 형식을 읽지 못했습니다.");

            string headers = Encoding.UTF8.GetString(body, headerStart, headerEnd - headerStart);
            var name = Regex.Match(headers, "filename=\"([^\"]*)\"", RegexOptions.IgnoreCase);
            if (!name.Success)
                name = Regex.Match(headers, "filename\\*=UTF-8''([^\\r\\n;]+)", RegexOptions.IgnoreCase);
            if (name.Success && name.Groups[1].Value.Length > 0)
                fileName = Path.GetFileName(Uri.UnescapeDataString(name.Groups[1].Value.Trim()));

            int dataStart = headerEnd + headerSep.Length;
            byte[] next = Encoding.UTF8.GetBytes("\r\n--" + boundary);
            int dataEnd = IndexOf(body, next, dataStart);
            if (dataEnd < 0)
                dataEnd = body.Length;
            int length = dataEnd - dataStart;
            if (length <= 0)
                throw new PortalInputException("파일이 비어 있습니다.");

            var file = new byte[length];
            Buffer.BlockCopy(body, dataStart, file, 0, length);
            return file;
        }

        private static int IndexOf(byte[] buffer, byte[] pattern, int start)
        {
            if (buffer == null || pattern == null || pattern.Length == 0 || start < 0)
                return -1;
            int last = buffer.Length - pattern.Length;
            for (int i = start; i <= last; i++)
            {
                int j = 0;
                for (; j < pattern.Length; j++)
                {
                    if (buffer[i + j] != pattern[j])
                        break;
                }
                if (j == pattern.Length)
                    return i;
            }
            return -1;
        }

        private static JObject ReadJson(HttpListenerRequest request)
        {
            if (!request.HasEntityBody)
                return new JObject();
            using (var reader = new StreamReader(request.InputStream, Encoding.UTF8))
            {
                string text = reader.ReadToEnd();
                if (string.IsNullOrWhiteSpace(text))
                    return new JObject();
                using (var json = new JsonTextReader(new StringReader(text)))
                {
                    json.DateParseHandling = DateParseHandling.None;
                    return JObject.Load(json);
                }
            }
        }

        private static string Value(JObject body, string name)
        {
            var token = body[name];
            return token == null ? "" : token.ToString();
        }

        private static IList<string> StringList(JObject body, string name)
        {
            var list = new List<string>();
            var token = body == null ? null : body[name];
            var array = token as JArray;
            if (array == null)
                return list;
            foreach (JToken item in array)
            {
                if (item == null || item.Type == JTokenType.Null)
                    continue;
                string value = item.ToString();
                if (!string.IsNullOrWhiteSpace(value))
                    list.Add(value.Trim());
            }
            return list;
        }

        private static bool Flag(JObject body, string name, bool missing = false)
        {
            var token = body == null ? null : body[name];
            if (token == null || token.Type == JTokenType.Null)
                return missing;
            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();
            return string.Equals(token.ToString(), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static double Num(JObject body, string name)
        {
            var token = body == null ? null : body[name];
            if (token == null || token.Type == JTokenType.Null)
                return 0;
            if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)
                return token.Value<double>();
            double value;
            if (double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return value;
            if (double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                return value;
            return 0;
        }

        private static double ParseDouble(string text, double missing)
        {
            if (string.IsNullOrWhiteSpace(text))
                return missing;
            double value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                return value;
            return missing;
        }

        private static void WriteRaw(HttpListenerContext context, int status, string json)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(PathMask.Clean(json ?? "{}"));
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.ContentLength64 = bytes.Length;
                context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                context.Response.OutputStream.Close();
            }
            catch
            {
                try { context.Response.Abort(); } catch { /* client already gone */ }
            }
        }

        private static void WriteJson(HttpListenerContext context, int status, object payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(PathMask.Clean(JsonConvert.SerializeObject(payload)));
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }

        private bool TryFontAsset(string path, out string fullPath, out string contentType)
        {
            fullPath = null;
            contentType = null;
            const string prefix = "/assets/fonts/";
            if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            string relative = path.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar);
            if (relative.Length == 0 || relative.IndexOf("..", StringComparison.Ordinal) >= 0)
                return false;
            string ext = Path.GetExtension(relative).ToLowerInvariant();
            if (ext == ".woff2") contentType = "font/woff2";
            else if (ext == ".woff") contentType = "font/woff";
            else return false;

            string root = Path.GetFullPath(Path.Combine(_wwwroot, "assets", "fonts"));
            fullPath = Path.GetFullPath(Path.Combine(root, relative));
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;
            return File.Exists(fullPath);
        }

        private bool TryUiAsset(string path, out string fullPath, out string contentType)
        {
            fullPath = null;
            contentType = null;
            const string prefix = "/assets/jcs-ui/";
            if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            string relative = path.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar);
            if (relative.Length == 0 || relative.IndexOf("..", StringComparison.Ordinal) >= 0)
                return false;
            string ext = Path.GetExtension(relative).ToLowerInvariant();
            if (ext == ".svg") contentType = "image/svg+xml";
            else if (ext == ".png") contentType = "image/png";
            else if (ext == ".ico") contentType = "image/x-icon";
            else if (ext == ".css") contentType = "text/css; charset=utf-8";
            else if (ext == ".js") contentType = "application/javascript; charset=utf-8";
            else if (ext == ".woff2") contentType = "font/woff2";
            else if (ext == ".woff") contentType = "font/woff";
            else return false;

            string root = Path.GetFullPath(Path.Combine(_wwwroot, "assets", "jcs-ui"));
            fullPath = Path.GetFullPath(Path.Combine(root, relative));
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;
            return File.Exists(fullPath);
        }

        private static void WriteFile(HttpListenerContext context, string path, string contentType, string downloadName = null)
        {
            if (!File.Exists(path))
            {
                WriteJson(context, 404, Err("파일을 찾을 수 없습니다.", "找不到文件。"));
                return;
            }

            const int bufferSize = 64 * 1024;
            bool headersSent = false;
            FileStream file = null;
            try
            {
                file = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize,
                    FileOptions.SequentialScan);
                context.Response.StatusCode = 200;
                context.Response.ContentType = contentType;
                context.Response.ContentLength64 = file.Length;
                if (!string.IsNullOrEmpty(downloadName))
                    context.Response.AddHeader("Content-Disposition", ContentDisposition(downloadName));
                headersSent = true;
                file.CopyTo(context.Response.OutputStream, bufferSize);
                context.Response.OutputStream.Close();
            }
            catch (Exception)
            {
                if (headersSent)
                {
                    // 본문을 일부라도 보낸 뒤에는 JSON 오류를 이어 붙이지 않는다.
                    try { context.Response.Abort(); } catch { }
                    return;
                }
                throw;
            }
            finally
            {
                if (file != null)
                    file.Dispose();
            }
        }
    }
}
