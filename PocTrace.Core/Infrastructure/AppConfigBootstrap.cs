using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// exe.config를 실행 폴더의 config\{ExeName}.config 에서 읽도록 한다.
    /// ConfigurationManager를 쓰기 전에 Main 맨 앞에서 한 번 호출한다.
    /// config에 없으면 기존처럼 exe 옆 .config를 쓴다(구배포 호환).
    /// </summary>
    public static class AppConfigBootstrap
    {
        public static string ActiveConfigPath { get; private set; }

        public static void PreferConfigFolder()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? ".";
                string exeName = ResolveExeFileName();
                if (string.IsNullOrEmpty(exeName))
                    return;

                string configName = exeName + ".config";
                string inFolder = Path.Combine(baseDir, "config", configName);
                string beside = Path.Combine(baseDir, configName);

                string use = null;
                if (File.Exists(inFolder))
                    use = Path.GetFullPath(inFolder);
                else if (File.Exists(beside))
                    use = Path.GetFullPath(beside);

                if (string.IsNullOrEmpty(use))
                    return;

                AppDomain.CurrentDomain.SetData("APP_CONFIG_FILE", use);
                ActiveConfigPath = use;
            }
            catch
            {
            }
        }

        public static string ConfigDirectory()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", "config");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private static string ResolveExeFileName()
        {
            try
            {
                ProcessModule module = Process.GetCurrentProcess().MainModule;
                if (module != null && !string.IsNullOrEmpty(module.FileName))
                    return Path.GetFileName(module.FileName);
            }
            catch
            {
            }
            try
            {
                Assembly entry = Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrEmpty(entry.Location))
                    return Path.GetFileName(entry.Location);
            }
            catch
            {
            }
            return null;
        }
    }
}
