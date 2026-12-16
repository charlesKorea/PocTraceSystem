using System;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PocTrace.Core.Composition;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Diagnostics;
using PocTrace.Core.Licensing;
using PocTrace.Startup;
using Serilog;

namespace PocTrace.Web
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            AppConfigBootstrap.PreferConfigFolder();
            string boot = null;
            try
            {
                boot = ExeBootFile.Start(PocTraceLocalPaths.Web);
                return RunCore(args);
            }
            catch (Exception ex)
            {
                ExeBootFile.Fail(boot, ex);
                Console.Error.WriteLine("시작에 실패했습니다. 같은 빌드의 PocTrace.Core.dll 만 exe 옆에 두세요. JLic와 Serilog는 exe 안에 있습니다.");
                Console.Error.WriteLine(boot);
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static int RunCore(string[] args)
        {
            bool openBrowser = !args.Any(a => string.Equals(a, "--no-browser", StringComparison.OrdinalIgnoreCase));

            SingleInstance instance;
            if (!SingleInstance.TryAcquire(out instance))
            {
                SingleInstance.NotifyDuplicate(SingleInstance.RunningUrl(), openBrowser && SettingBool("OpenBrowser", true));
                return 3;
            }

            LogRetention.CleanOnStartup(PocTraceLocalPaths.Web);
            ExeUseSession use = null;
            try { use = ExeUseLog.Open(PocTraceLocalPaths.Web); }
            catch { }

            JHookLog.EnsureRoot();
            MemoryLoadLog.Initialize(JHookLog.EnsureRoot());

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    JHookLog.LogicFilePath,
                    shared: true,
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            try
            {
                TraceAppVersion.Current = TraceAppVersion.Display();
                bool demoLock = WebDemoLock.IsPresent();
                var lic = demoLock ? PocTraceLicense.BeginDemoAdmin() : PocTraceLicense.Verify();
                if (!lic.Success)
                {
                    Log.Error("License failed: {Code} {Error}", lic.ErrorCode, lic.Error);
                    Console.Error.WriteLine("라이선스 오류: " + lic.Error);
                    Console.Error.WriteLine("앱 폴더에 Lic\\jlab.lic 를 두고 AccessApps에 PT 또는 AL 을 넣으세요.");
                    return 2;
                }
                if (demoLock)
                    Log.Warning("test.lock — license check skipped, user={User} group=Admin", lic.UserName);
                JHookLog.SetLicenseUser(lic.UserName);
                // 라이선스 사용자명이 정해진 뒤 같은 날 파일로 다시 연다.
                Log.CloseAndFlush();
                Log.Logger = new LoggerConfiguration()
                    .MinimumLevel.Information()
                    .WriteTo.File(
                        JHookLog.LogicFilePath,
                        shared: true,
                        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
                    .CreateLogger();
                MemoryLoadLog.Initialize(JHookLog.EnsureRoot());
                Log.Information("License ok user={User} group={Group} extra={Extra} version={Ver} log={Log}",
                    lic.UserName, lic.Group, PocTraceLicense.CanUseExtraTools(lic),
                    TraceAppVersion.Display(), JHookLog.LogicFilePath);
                if (use != null)
                    use.SetLicenseUser(lic.UserName);

                string maintKo;
                string maintZh;
                string lockPath;
                if (MaintenanceGate.ShouldBlockNonAdmin(
                        lic.HasGroup("Admin"), out maintKo, out maintZh, out lockPath))
                {
                    string msg = MaintenanceGate.CombinedMessage(maintKo, maintZh);
                    Log.Warning("Maintenance lock {Path}: exit non-admin", lockPath);
                    try
                    {
                        MessageBox.Show(msg, "PocTrace", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch
                    {
                        Console.Error.WriteLine(msg);
                    }
                    return 4;
                }

                if (GlobalConfig.AllowDatabaseFallback)
                    Log.Warning("AllowDatabaseFallback=true 입니다. 웹 포털은 공유 캐시만 읽는 구성이 맞습니다.");

                var services = PocTraceAppServices.Create(Log.Logger, GlobalConfig.AllowDatabaseFallback);
                var portal = new PortalService(services, lic);
                var server = new PortalServer(portal);

                string host = Setting("ListenHost", "127.0.0.1");
                int port = SettingInt("ListenPort", 5088);
                string prefix = server.Start(host, port);
                instance.Publish(prefix);

                BrowserWatch watch = null;
                if (SettingBool("AutoExitOnBrowserClose", true))
                {
                    watch = new BrowserWatch(
                        TimeSpan.FromSeconds(SettingInt("AutoExitStaleSeconds", 180)),
                        TimeSpan.FromSeconds(SettingInt("AutoExitGraceSeconds", 12)),
                        () => portal.HasRunningJob);
                    watch.IdleExit += () =>
                    {
                        Log.Information("브라우저 화면이 모두 닫혀 Web.exe 를 종료합니다.");
                        Console.WriteLine("브라우저 화면이 닫혀 종료합니다.");
                        server.RequestStop();
                    };
                    server.Watch = watch;
                    watch.Start();
                }

                Log.Information("PocTrace.Web listening at {Url}", prefix);
                Log.Information("SharedCachePath={Path} TargetDatabases={Dbs}",
                    GlobalConfig.SharedCachePath,
                    string.Join(",", GlobalConfig.TargetDatabases));

                bool wantBrowser = openBrowser && SettingBool("OpenBrowser", true);
                if (wantBrowser)
                    OpenBrowser(prefix);

                Console.WriteLine("PocTrace.Web " + prefix);
                Console.WriteLine("이 창을 닫으면 웹 화면도 멈춥니다. Viewer exe는 그대로 사용할 수 있습니다.");
                if (watch != null)
                    Console.WriteLine("브라우저 화면을 모두 닫으면 이 프로그램도 자동으로 종료됩니다.");
                server.RunUntilEnter();
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "PocTrace.Web failed to start");
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
            finally
            {
                try { instance.Dispose(); }
                catch { }
                try { if (use != null) use.Dispose(); }
                catch { }
                Log.CloseAndFlush();
            }
        }

        private static void OpenBrowser(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "브라우저를 열지 못했습니다. 주소창에 {Url} 를 입력하세요.", url);
            }
        }

        private static string Setting(string key, string fallback)
        {
            string value = ConfigurationManager.AppSettings[key];
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static int SettingInt(string key, int fallback)
        {
            int parsed;
            return int.TryParse(Setting(key, ""), out parsed) && parsed > 0 ? parsed : fallback;
        }

        private static bool SettingBool(string key, bool fallback)
        {
            bool parsed;
            return bool.TryParse(Setting(key, ""), out parsed) ? parsed : fallback;
        }
    }

    /// <summary>PocTrace.Web.exe 실행 폴더의 test.lock 이면 시연용 Admin.</summary>
    internal static class WebDemoLock
    {
        public const string FileName = "test.lock";

        public static bool IsPresent()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory ?? ".";
                return File.Exists(Path.Combine(dir, FileName));
            }
            catch
            {
                return false;
            }
        }
    }
}
