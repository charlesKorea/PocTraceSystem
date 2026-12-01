using System;
using System.IO;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 실행할 때 최근 10일보다 오래된 로그 파일을 지운다.
    /// 로컬 %LocalAppData%\PocTrace\{app}\logs, 공용 App\logs, exe 폴더 log(SVDI 공유 폴더 포함)를 본다.
    /// 로그는 날짜별 파일로 쓰므로 마지막 수정 시각으로 판단한다. 캐시, 검수 이력, config는 건드리지 않는다.
    /// </summary>
    public static class LogRetention
    {
        public const int KeepDays = 10;

        private static readonly string[] Patterns = { "*.log", "*.txt", "*.old" };

        public static void CleanOnStartup(string appName)
        {
            string app = string.IsNullOrWhiteSpace(appName) ? "App" : appName.Trim();
            Clean(Path.Combine(PocTraceLocalPaths.Root, app, "logs"));
            Clean(Path.Combine(PocTraceLocalPaths.Root, "App", "logs"));
            Clean(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log"));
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
                        files = Directory.GetFiles(directory, pattern, SearchOption.AllDirectories);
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
                            // 다른 사용자가 쓰는 중이면 다음 실행에서 지운다.
                        }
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
    }
}
