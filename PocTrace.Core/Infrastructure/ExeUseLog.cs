using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// Web만 exe\log\web-yyyyMMdd.log 에 OPEN/CLOSE를 남긴다. open\ 마커는 쓰지 않는다.
    /// </summary>
    public static class ExeUseLog
    {
        public static ExeUseSession Open(string appName)
        {
            return new ExeUseSession(appName);
        }
    }

    public sealed class ExeUseSession : IDisposable
    {
        private readonly string _appName;
        private readonly string _logPath;
        private readonly string _winUser;
        private readonly string _machine;
        private readonly int _pid;
        private readonly int _sessionId;
        private readonly string _exePath;
        private string _licenseUser = "";
        private int _closed;
        private readonly bool _writeWebDayLog;

        internal ExeUseSession(string appName)
        {
            _appName = string.IsNullOrWhiteSpace(appName) ? "App" : appName.Trim();
            _writeWebDayLog = string.Equals(_appName, PocTraceLocalPaths.Web, StringComparison.OrdinalIgnoreCase);
            _winUser = WindowsUser();
            _machine = Environment.MachineName ?? "";
            _pid = Process.GetCurrentProcess().Id;
            _sessionId = Process.GetCurrentProcess().SessionId;
            _exePath = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                ProcessModule module = Process.GetCurrentProcess().MainModule;
                if (module != null && !string.IsNullOrEmpty(module.FileName))
                    _exePath = module.FileName;
            }
            catch
            {
            }

            _logPath = _writeWebDayLog ? JHookLog.WebDayLogPath() : null;
            if (_writeWebDayLog)
                Append("OPEN");
            AppDomain.CurrentDomain.ProcessExit += delegate { Dispose(); };
        }

        public void SetLicenseUser(string licenseUser)
        {
            _licenseUser = licenseUser ?? "";
            JHookLog.SetLicenseUser(_licenseUser);
            if (_writeWebDayLog)
                Append("LICENSE");
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0)
                return;
            try
            {
                if (_writeWebDayLog)
                    Append("CLOSE");
            }
            catch
            {
            }
        }

        private void Append(string action)
        {
            if (string.IsNullOrEmpty(_logPath))
                return;
            string line = Stamp()
                + " " + action
                + " app=" + _appName
                + " licUser=" + _licenseUser
                + " winUser=" + _winUser
                + " machine=" + _machine
                + " pid=" + _pid
                + " session=" + _sessionId
                + " exe=" + _exePath;
            AppendLine(_logPath, line);
        }

        private static void AppendLine(string path, string line)
        {
            Mutex mutex = null;
            bool owned = false;
            try
            {
                mutex = new Mutex(false, @"Global\PocTraceExeUseLog");
                try
                {
                    owned = mutex.WaitOne(1500);
                }
                catch (AbandonedMutexException)
                {
                    owned = true;
                }
            }
            catch
            {
                mutex = null;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.WriteLine(line);
                }
            }
            finally
            {
                if (mutex != null)
                {
                    try
                    {
                        if (owned)
                            mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }
                    mutex.Dispose();
                }
            }
        }

        private static string WindowsUser()
        {
            string domain = Environment.UserDomainName ?? "";
            string name = Environment.UserName ?? "";
            if (domain.Length == 0)
                return name;
            return domain + "\\" + name;
        }

        private static string Stamp()
        {
            return DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz");
        }
    }
}
