using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Core
{
    /// <summary>Small JSON and file helpers (built into .NET Framework, so no extra DLLs to ship).</summary>
    public static class Json
    {
        static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Serialize(object value) => Serializer.Serialize(value);
        public static T Deserialize<T>(string json) => Serializer.Deserialize<T>(json);
        public static object Parse(string json) => Serializer.DeserializeObject(json);

        public static string Str(object dict, string key) =>
            dict is IDictionary<string, object> d && d.TryGetValue(key, out var v) ? v as string ?? v?.ToString() : null;

        public static object Get(object dict, string key) =>
            dict is IDictionary<string, object> d && d.TryGetValue(key, out var v) ? v : null;

        public static IEnumerable<object> List(object value) =>
            value is IEnumerable e && !(value is string) ? e.Cast<object>() : Enumerable.Empty<object>();

        public static T Load<T>(string path) where T : new()
        {
            try
            {
                if (File.Exists(path)) return Deserialize<T>(File.ReadAllText(path)) ?? new T();
            }
            catch { /* a broken file just falls back to defaults */ }
            return new T();
        }

        public static void Save(string path, object value) => FileUtil.WriteAllTextAtomic(path, Serialize(value));
    }

    public static class FileUtil
    {
        public static void WriteAllTextAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        public static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        public static string HashFile(string path)
        {
            try { return Hash(File.ReadAllBytes(path)); }
            catch { return null; }
        }

        public static string SafeName(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var clean = new string(name.Trim().Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim('.', ' ');
            return clean.Length == 0 ? "Preset" : clean;
        }
    }

    /// <summary>User settings, stored in %AppData%\RobloxCursorChanger\settings.json.</summary>
    public class AppSettings
    {
        public int Size { get; set; } = 64;          // 32, 64, 128 or 0 for the picture's own size
        public int Scale { get; set; } = 100;        // percent of the canvas the picture fills
        public bool KeepAfterUpdates { get; set; } = true;
        public bool CheckForUpdates { get; set; } = true;
        /// <summary>Auto (follow Windows), Light, Dark, 1x1x1x1 or Sixer.</summary>
        public string ThemeMode { get; set; } = "Auto";
        public bool CharacterStyle { get; set; } = true;
        public List<string> DisabledTargets { get; set; } = new List<string>();
        public List<string> CustomLaunchers { get; set; } = new List<string>();
        public Dictionary<string, string> Slots { get; set; } = new Dictionary<string, string>();

        static string FilePath => Path.Combine(AppInfo.RoamingDir, "settings.json");

        public static AppSettings Load()
        {
            var s = Json.Load<AppSettings>(FilePath);
            s.DisabledTargets = s.DisabledTargets ?? new List<string>();
            s.CustomLaunchers = s.CustomLaunchers ?? new List<string>();
            s.Slots = s.Slots ?? new Dictionary<string, string>();
            if (s.Size != 0 && s.Size != 32 && s.Size != 64 && s.Size != 128) s.Size = 64;
            s.Scale = Math.Max(10, Math.Min(100, s.Scale));
            if (!ThemeManager.IsKnown(s.ThemeMode)) s.ThemeMode = ThemeManager.Auto;
            return s;
        }

        public void Save()
        {
            try { Json.Save(FilePath, this); } catch { /* settings are best effort */ }
        }
    }

    /// <summary>Hashes of every cursor file this app has written, so we never back up or delete someone else's files.</summary>
    public class AppState
    {
        public List<string> WrittenHashes { get; set; } = new List<string>();

        static string FilePath => Path.Combine(AppInfo.LocalDir, "state.json");

        public static AppState Load()
        {
            var s = Json.Load<AppState>(FilePath);
            s.WrittenHashes = s.WrittenHashes ?? new List<string>();
            return s;
        }

        public bool IsOurs(string hash) => hash != null && WrittenHashes.Contains(hash);

        public void Remember(string hash)
        {
            if (hash == null || WrittenHashes.Contains(hash)) return;
            WrittenHashes.Add(hash);
            if (WrittenHashes.Count > 500) WrittenHashes.RemoveRange(0, WrittenHashes.Count - 500);
        }

        public void Save()
        {
            try { Json.Save(FilePath, this); } catch { }
        }
    }
}
