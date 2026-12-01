using System;
using System.IO;
using System.Windows.Forms;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Licensing;
using PocTrace.Startup;
using Serilog;

namespace PocTrace.DeletedPipeLength
{
    static class Program
    {
        [STAThread]
        static int Main()
        {
            string boot = null;
            try
            {
                boot = ExeBootFile.Start(PocTraceLocalPaths.DeletedPipeLength);
                return RunCore();
            }
            catch (Exception ex)
            {
                ExeBootFile.Fail(boot, ex);
                try
                {
                    MessageBox.Show(
                        "시작에 실패했습니다.\r\n"
                        + "옆에 둘 DLL은 같은 빌드의 64비트 PocTrace.Core.dll 하나입니다.\r\n"
                        + "JLic.Core.dll과 Serilog.dll은 exe 안에 있습니다. 그 파일들을 폴더에 두지 마세요.\r\n"
                        + "32비트 exe가 64비트 Core.dll을 열면 System.BadImageFormatException이 납니다. 이 프로그램은 64비트로 다시 빌드해야 합니다.\r\n"
                        + boot + "\r\n\r\n" + ex,
                        "PocTrace.DeletedPipeLength",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                catch
                {
                }
                return 1;
            }
        }

        static int RunCore()
        {
            LogRetention.CleanOnStartup(PocTraceLocalPaths.DeletedPipeLength);
            ExeUseSession use = null;
            try
            {
                use = ExeUseLog.Open(PocTraceLocalPaths.DeletedPipeLength);
            }
            catch
            {
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                string logDirectory = PocTraceLocalPaths.LogsDirectory(PocTraceLocalPaths.DeletedPipeLength);
                string logFile = Path.Combine(logDirectory, "deleted-pipe-" + DateTime.Now.ToString("yyyyMMdd") + ".txt");
                Log.Logger = new LoggerConfiguration()
                    .MinimumLevel.Debug()
                    .WriteTo.File(
                        Path.Combine(logDirectory, "deleted-pipe-.txt"),
                        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}",
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: LogRetention.KeepDays,
                        flushToDiskInterval: TimeSpan.FromSeconds(1),
                        shared: true)
                    .CreateLogger();
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "deleted-pipe-log.path.txt"), logFile);
                }
                catch (Exception pointerEx)
                {
                    Log.Warning(pointerEx, "Could not write deleted-pipe-log.path.txt");
                }
                Log.Information("Log file {Path}", logFile);
                if (!string.IsNullOrEmpty(SecretConfigStore.Notice))
                    Log.Information("{Notice}", SecretConfigStore.Notice);

                var lic = PocTraceLicense.Verify();
                if (!lic.Success)
                {
                    Log.Error("License failed: {Code} {Error}", lic.ErrorCode, lic.Error);
                    MessageBox.Show(lic.Error, "PocTrace 라이선스", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 2;
                }
                if (use != null)
                    use.SetLicenseUser(lic.UserName);
                if (!PocTraceLicense.CanUseExtraTools(lic))
                {
                    MessageBox.Show(
                        "삭제 배관 길이 집계는 2차 권한에서 사용할 수 없습니다.",
                        "PocTrace 라이선스",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 2;
                }
                if (GlobalConfig.ActiveSchema != SchemaKind.S5d)
                {
                    MessageBox.Show(
                        "이 도구는 S5D만 읽습니다. App.config의 SchemaKind를 S5d로 두세요.",
                        "PocTrace.DeletedPipeLength",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 4;
                }

                Log.Information("PocTrace.DeletedPipeLength starting. user={User}", lic.UserName);
                Application.Run(new MainForm());
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    Log.Fatal(ex, "DeletedPipeLength startup failed");
                }
                catch
                {
                }
                ExeBootFile.Fail(ExeBootFile.PathFor(PocTraceLocalPaths.DeletedPipeLength), ex);
                MessageBox.Show(ex.ToString(), "PocTrace.DeletedPipeLength", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            finally
            {
                try
                {
                    if (use != null)
                        use.Dispose();
                }
                catch
                {
                }
                Log.CloseAndFlush();
            }
        }
    }
}
