using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using PocTrace.Core.Infrastructure;
using Serilog;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// Daily Report 이력 파일. 읽기 실패 시 기존 파일을 빈 목록으로 덮지 않고,
    /// 저장은 임시 파일에 쓴 뒤 교체한다.
    /// </summary>
    public static class HistoryFileStore
    {
        public static bool TryReadList<T>(string path, out List<T> list)
        {
            list = new List<T>();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return true;
            try
            {
                string json = TextFileEncoding.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                    return false;
                var loaded = JsonConvert.DeserializeObject<List<T>>(json);
                if (loaded == null)
                    return false;
                list = loaded;
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[History] read failed {Path}", path);
                TryBackup(path);
                list = new List<T>();
                return false;
            }
        }

        public static bool TryWriteList<T>(string path, IList<T> list)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string tempPath = path + ".tmp";
            string bakPath = path + ".bak";
            try
            {
                string json = JsonConvert.SerializeObject(list ?? new List<T>(), Formatting.Indented);
                TextFileEncoding.WriteAllText(tempPath, json);
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, bakPath, true);
                    TryDelete(bakPath);
                }
                else
                {
                    File.Move(tempPath, path);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[History] write failed {Path}", path);
                TryDelete(tempPath);
                return false;
            }
        }

        private static void TryBackup(string path)
        {
            try
            {
                string backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Copy(path, backup, true);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "[History] backup failed {Path}", path);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
