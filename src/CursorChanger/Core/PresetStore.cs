using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Core
{
    public class PresetInfo
    {
        public string Name { get; set; }
        public int Size { get; set; } = 64;
        public int Scale { get; set; } = 100;
        public DateTime Saved { get; set; }
        /// <summary>Slot key to file name inside the preset folder.</summary>
        public Dictionary<string, string> Files { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// Presets live in %AppData%\RobloxCursorChanger\Presets\&lt;name&gt;\ with copies of the pictures,
    /// so a preset keeps working even if the original files are moved or deleted.
    /// </summary>
    public static class PresetStore
    {
        public static string Root => Path.Combine(AppInfo.RoamingDir, "Presets");

        public static List<string> List()
        {
            if (!Directory.Exists(Root)) return new List<string>();
            return Directory.GetDirectories(Root)
                .Where(d => File.Exists(Path.Combine(d, "preset.json")))
                .Select(d => Json.Load<PresetInfo>(Path.Combine(d, "preset.json")).Name ?? Path.GetFileName(d))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static bool Exists(string name) => File.Exists(Path.Combine(DirFor(name), "preset.json"));

        public static void Save(string name, IDictionary<string, string> slotFiles, int size, int scale)
        {
            var dir = DirFor(name);
            var staging = dir + ".saving";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            var info = new PresetInfo { Name = name.Trim(), Size = size, Scale = scale, Saved = DateTime.Now };
            foreach (var kv in slotFiles)
            {
                if (string.IsNullOrEmpty(kv.Value) || !File.Exists(kv.Value)) continue;
                var fileName = kv.Key + Path.GetExtension(kv.Value).ToLowerInvariant();
                File.Copy(kv.Value, Path.Combine(staging, fileName), true);
                info.Files[kv.Key] = fileName;
            }
            File.WriteAllText(Path.Combine(staging, "preset.json"), Json.Serialize(info));

            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(staging, dir);
        }

        public static PresetInfo Load(string name, out Dictionary<string, string> slotPaths)
        {
            var dir = DirFor(name);
            var info = Json.Load<PresetInfo>(Path.Combine(dir, "preset.json"));
            slotPaths = new Dictionary<string, string>();
            foreach (var kv in info.Files ?? new Dictionary<string, string>())
            {
                var path = Path.Combine(dir, Path.GetFileName(kv.Value));
                if (File.Exists(path)) slotPaths[kv.Key] = path;
            }
            return info;
        }

        public static void Delete(string name)
        {
            var dir = DirFor(name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        static string DirFor(string name) => Path.Combine(Root, FileUtil.SafeName(name));
    }
}
