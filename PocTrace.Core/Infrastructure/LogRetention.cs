using System;
using System.IO;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 실행 시 7일보다 오래된 로그를 지운다.
    /// D:\jHookLog, exe\log, 예전 LocalAppData 로그를 본다.
    /// Web exe\log 는 web-yyyyMMdd.log 만 남기고 open\·기타는 제거한다.
    /// </summary>
    public static class LogRetention
    {
        public const int KeepDays = 7;

        private static readonly string[] Patterns = { "*.log", "*.txt", "*.old" };

        public static void CleanOnStartup(string appName)
        {
            string app = string.IsNullOrWhiteSpace(appName) ? "App" : appName.Trim();
            Clean(JHookLog.EnsureRoot());
            CleanExeLogFolder(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log"),
                app);
            Clean(Path.Combine(PocTraceLocalPaths.Root, app, "logs"));
            Clean(Path.Combine(PocTraceLocalPaths.Root, "App", "logs"));
        }

        public static int Clean(string directory)
        {
            int deleted = 0;
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                    return 0;

                DateTime cutoff = DateTime.Now.AddDays(-KeepDays);
                foreach (string pattern in Patterns)
                {
                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (string file in files)
                    {
                        try
                        {
                            if (File.GetLastWriteTime(file) >= cutoff)
                                continue;
                            File.Delete(file);
                            deleted++;
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
            return deleted;
        }

        /// <summary>
        /// open\ 은 항상 제거. Web이면 web-yyyyMMdd.log 외 즉시 삭제(7일 지난 web도 삭제).
        /// Admin/그 외는 날짜만으로 오래된 파일 삭제.
        /// </summary>
        public static int CleanExeLogFolder(string directory, string appName)
        {
            int deleted = 0;
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                    return 0;

                string openDir = Path.Combine(directory, "open");
                if (Directory.Exists(openDir))
                {
                    try
                    {
                        foreach (string file in Directory.GetFiles(openDir, "*", SearchOption.AllDirectories))
                        {
                            try
                            {
                                File.Delete(file);
                                deleted++;
                            }
                            catch
                            {
                            }
                        }
                        try { Directory.Delete(openDir, true); } catch { }
                    }
                    catch
                    {
                    }
                }

                bool webApp = string.Equals(appName, PocTraceLocalPaths.Web, StringComparison.OrdinalIgnoreCase);
                DateTime cutoff = DateTime.Now.AddDays(-KeepDays);
                string[] files;
                try
                {
                    files = Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly);
                }
                catch
                {
                    return deleted;
                }

                foreach (string file in files)
                {
                    try
                    {
                        string name = Path.GetFileName(file) ?? "";
                        bool isWebDay = name.StartsWith(JHookLog.WebDayPrefix, StringComparison.OrdinalIgnoreCase)
                            && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase);

                        if (webApp)
                        {
                            if (isWebDay)
                            {
                                if (File.GetLastWriteTime(file) < cutoff)
                                {
                                    File.Delete(file);
                                    deleted++;
                                }
                                continue;
                            }
                            File.Delete(file);
                            deleted++;
                            continue;
                        }

                        if (File.GetLastWriteTime(file) < cutoff)
                        {
                            File.Delete(file);
                            deleted++;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return deleted;
        }

        public static string DayStamp()
        {
            return DateTime.Now.ToString("yyyyMMdd");
        }

        public static string ShortDayStamp()
        {
            return DateTime.Now.ToString("yyMMdd");
        }
    }
}
