using System;
using System.IO;
using System.Text;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 로직 진단 로그는 D:\jHookLog\jHooklog_{라이선스사용자}_yyMMdd.log 에 남긴다.
    /// Web 실행 표시만 exe\log\web-yyyyMMdd.log 를 유지한다.
    /// </summary>
    public static class JHookLog
    {
        public const string RootDrivePath = @"D:\jHookLog";
        public const string WebDayPrefix = "web-";

        private static readonly object Gate = new object();
        private static string _licenseUser = "unknown";
        private static string _logicPath;

        public static string RootDirectory
        {
            get { return RootDrivePath; }
        }

        public static string LogicFilePath
        {
            get
            {
                lock (Gate)
                {
                    EnsureLogicPath();
                    return _logicPath;
                }
            }
        }

        public static string LicenseUser
        {
            get
            {
                lock (Gate)
                    return _licenseUser;
            }
        }

        public static void SetLicenseUser(string userName)
        {
            lock (Gate)
            {
                string next = SafeName(userName);
                if (string.Equals(_licenseUser, next, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(_logicPath))
                    return;
                _licenseUser = next;
                _logicPath = null;
                EnsureLogicPath();
            }
        }

        public static string EnsureRoot()
        {
            try
            {
                Directory.CreateDirectory(RootDrivePath);
                return RootDrivePath;
            }
            catch
            {
                string fallback = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory ?? ".",
                    "jHookLog");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        public static string WebDayLogPath()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", "log");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, WebDayPrefix + DateTime.Now.ToString("yyyyMMdd") + ".log");
        }

        public static void Write(string category, string message)
        {
            try
            {
                string line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")
                    + " [" + (category ?? "log") + "] "
                    + (message ?? "");
                AppendLine(LogicFilePath, line);
            }
            catch
            {
            }
        }

        public static void WriteBlock(string category, string block)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"));
                sb.Append(" [").Append(category ?? "log").AppendLine("]");
                if (!string.IsNullOrEmpty(block))
                    sb.AppendLine(block);
                AppendLine(LogicFilePath, sb.ToString().TrimEnd());
            }
            catch
            {
            }
        }

        private static void EnsureLogicPath()
        {
            if (!string.IsNullOrEmpty(_logicPath))
                return;
            string root;
            try
            {
                root = EnsureRoot();
            }
            catch
            {
                root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", "jHookLog");
                Directory.CreateDirectory(root);
            }
            _logicPath = Path.Combine(
                root,
                "jHooklog_" + _licenseUser + "_" + DateTime.Now.ToString("yyMMdd") + ".log");
        }

        private static void AppendLine(string path, string line)
        {
            if (string.IsNullOrEmpty(path))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            using (var stream = new FileStream(
                path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.WriteLine(line);
            }
        }

        public static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "unknown";
            string text = value.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                text = text.Replace(c, '_');
            text = text.Replace(' ', '_');
            if (text.Length > 40)
                text = text.Substring(0, 40);
            return text.Length == 0 ? "unknown" : text;
        }
    }
}
