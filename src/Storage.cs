using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SpotHush
{
    public static class Storage
    {
        private static readonly object SyncLock = new object();
        private static string _customDirectory;

        public static string DataDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_customDirectory))
                {
                    return _customDirectory;
                }
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "SpotHush");
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDirectory, "config.json"); }
        }

        public static string StatsPath
        {
            get { return Path.Combine(DataDirectory, "stats.json"); }
        }

        // Used by unit tests to isolate reads/writes from real user AppData.
        public static void SetCustomDirectory(string path)
        {
            lock (SyncLock)
            {
                _customDirectory = path;
            }
        }

        public static AppConfig LoadConfig()
        {
            lock (SyncLock)
            {
                AppConfig config = ReadJson<AppConfig>(ConfigPath);
                if (config == null)
                {
                    config = new AppConfig();
                }
                config.Normalize();
                return config;
            }
        }

        public static void SaveConfig(AppConfig config)
        {
            if (config == null) return;
            lock (SyncLock)
            {
                config.Normalize();
                WriteJsonAtomic(ConfigPath, config);
            }
        }

        public static AppStats LoadStats()
        {
            lock (SyncLock)
            {
                AppStats stats = ReadJson<AppStats>(StatsPath);
                if (stats == null)
                {
                    stats = new AppStats();
                }
                stats.EnsureToday();
                return stats;
            }
        }

        public static void SaveStats(AppStats stats)
        {
            if (stats == null) return;
            lock (SyncLock)
            {
                stats.EnsureToday();
                WriteJsonAtomic(StatsPath, stats);
            }
        }

        public static T ReadJson<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return null;

                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    return serializer.ReadObject(ms) as T;
                }
            }
            catch
            {
                return null;
            }
        }

        public static void WriteJsonAtomic<T>(string path, T value) where T : class
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                byte[] payload;
                using (MemoryStream ms = new MemoryStream())
                {
                    using (var writer = JsonReaderWriterFactory.CreateJsonWriter(
                        ms, Encoding.UTF8, false, true, "  "))
                    {
                        serializer.WriteObject(writer, value);
                        writer.Flush();
                    }
                    payload = ms.ToArray();
                }

                string tempPath = path + ".tmp";
                File.WriteAllBytes(tempPath, payload);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tempPath, path, null);
                    }
                    catch
                    {
                        File.Copy(tempPath, path, true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            catch
            {
                // Non-fatal persistence failure: keep runtime guard working.
            }
        }
    }
}
