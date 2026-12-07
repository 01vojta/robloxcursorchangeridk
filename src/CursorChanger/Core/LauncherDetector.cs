using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Core
{
    public sealed class CursorSlot
    {
        public CursorSlot(string key, string name, string hint, string relativePath)
        {
            Key = key; DisplayName = name; Hint = hint; RelativePath = relativePath;
        }

        public string Key { get; }
        public string DisplayName { get; }
        public string Hint { get; }
        /// <summary>Path inside a Roblox version folder (and inside a bootstrapper's Modifications folder).</summary>
        public string RelativePath { get; }

        public static readonly CursorSlot[] All =
        {
            new CursorSlot("ArrowCursor", "Arrow", "Your normal pointer", @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png"),
            new CursorSlot("ArrowFarCursor", "Arrow (far)", "Over things out of reach", @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png"),
            new CursorSlot("IBeamCursor", "Text beam", "Over text boxes", @"content\textures\Cursors\KeyboardMouse\IBeamCursor.png"),
            new CursorSlot("MouseLockedCursor", "Shift lock", "The dot in shift lock", @"content\textures\MouseLockedCursor.png"),
        };
    }

    /// <summary>One place Roblox runs from: the official install or a bootstrapper (Bloxstrap, Fishstrap, ...).</summary>
    public sealed class LaunchTarget
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsNative { get; set; }
        public string RootDir { get; set; }
        /// <summary>Bootstrapper "Modifications" folder; files here are copied into every new Roblox version.</summary>
        public string ModsDir { get; set; }
        public List<string> PlayerVersionDirs { get; } = new List<string>();
        public string Warning { get; set; }
        /// <summary>A folder the user added by hand.</summary>
        public bool IsCustom { get; set; }

        public bool IsAvailable => PlayerVersionDirs.Count > 0 || ModsDir != null;
    }

    public static class LauncherDetector
    {
        static readonly string[] VersionFolders = { "Versions", "RblxVersions", @"Roblox\Versions" };
        const string PlayerExe = "RobloxPlayerBeta.exe";

        /// <param name="customDirs">Launcher folders the user added by hand (any name, any place).</param>
        public static List<LaunchTarget> Detect(IEnumerable<string> customDirs = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<LaunchTarget>();

            // Official Roblox: per-user install, plus the older machine-wide locations.
            var native = new LaunchTarget { Id = "native", Name = "Roblox", IsNative = true, RootDir = Path.Combine(local, "Roblox") };
            var nativeRoots = new[]
            {
                Path.Combine(local, "Roblox"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Roblox"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roblox"),
            };
            foreach (var root in nativeRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                seen.Add(Norm(root));
                native.PlayerVersionDirs.AddRange(FindPlayerDirs(Path.Combine(root, "Versions")));
            }
            result.Add(native);

            // Bootstrappers: anything that keeps its own Roblox copy or a Modifications folder.
            var candidates = new List<string>();
            try { candidates.AddRange(Directory.GetDirectories(local)); } catch { }
            candidates.AddRange(RegistryInstallLocations());

            var bootstrappers = new List<LaunchTarget>();
            foreach (var dir in candidates)
            {
                var key = Norm(dir);
                if (!seen.Add(key) || key.Equals(Norm(AppInfo.LocalDir), StringComparison.OrdinalIgnoreCase)) continue;
                var t = Probe(dir);
                if (t != null) bootstrappers.Add(t);
            }
            result.AddRange(bootstrappers.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase));

            foreach (var dir in customDirs ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                var existing = result.FirstOrDefault(t => Norm(t.RootDir).Equals(Norm(dir), StringComparison.OrdinalIgnoreCase));
                if (existing != null) { existing.IsCustom = true; continue; }
                var custom = ProbeCustom(dir);
                if (custom != null) result.Add(custom);
            }
            return result;
        }

        public static bool IsRobloxRunning()
        {
            try { return Process.GetProcessesByName("RobloxPlayerBeta").Length > 0; }
            catch { return false; }
        }

        /// <summary>
        /// Probes a folder the user picked. Accepts a launcher folder (with Versions/Modifications),
        /// a Versions folder, or a single Roblox version folder. A missing folder still shows, as "Not found".
        /// </summary>
        public static LaunchTarget ProbeCustom(string dir)
        {
            var t = Probe(dir, strict: false) ?? new LaunchTarget
            {
                Id = "path:" + Norm(dir).ToLowerInvariant(),
                Name = Path.GetFileName(dir.TrimEnd('\\', '/')),
                RootDir = dir,
            };
            if (Directory.Exists(dir))
            {
                if (File.Exists(Path.Combine(dir, PlayerExe)) && !t.PlayerVersionDirs.Contains(dir)) t.PlayerVersionDirs.Add(dir);
                foreach (var d in FindPlayerDirs(dir)) if (!t.PlayerVersionDirs.Contains(d)) t.PlayerVersionDirs.Add(d);
            }
            t.IsCustom = true;
            t.Name = FriendlyName(dir);
            return t;
        }

        /// <summary>"...\Fishstrap\Versionsersion-abc" is shown as "Fishstrap".</summary>
        static string FriendlyName(string dir)
        {
            var parts = Norm(dir).Split(Path.DirectorySeparatorChar).Where(p => p.Length > 0).ToList();
            while (parts.Count > 1)
            {
                var last = parts[parts.Count - 1];
                if (last.StartsWith("version-", StringComparison.OrdinalIgnoreCase)
                    || VersionFolders.Any(v => v.Equals(last, StringComparison.OrdinalIgnoreCase))
                    || last.Equals("Roblox", StringComparison.OrdinalIgnoreCase) && parts.Count > 2 && parts[parts.Count - 2].IndexOf("strap", StringComparison.OrdinalIgnoreCase) >= 0)
                    parts.RemoveAt(parts.Count - 1);
                else break;
            }
            return parts[parts.Count - 1];
        }

        static LaunchTarget Probe(string dir, bool strict = true)
        {
            if (!Directory.Exists(dir)) return null;
            var name = Path.GetFileName(dir.TrimEnd('\\', '/'));
            var players = new List<string>();
            foreach (var sub in VersionFolders) players.AddRange(FindPlayerDirs(Path.Combine(dir, sub)));

            var mods = Path.Combine(dir, "Modifications");
            bool hasMods = Directory.Exists(mods);
            if (players.Count == 0)
            {
                if (!hasMods) return null;
                bool looksLikeLauncher = name.IndexOf("strap", StringComparison.OrdinalIgnoreCase) >= 0
                                         || File.Exists(Path.Combine(dir, name + ".exe"));
                if (!looksLikeLauncher && strict) return null;
            }

            var t = new LaunchTarget
            {
                Id = "path:" + Norm(dir).ToLowerInvariant(),
                Name = name,
                RootDir = dir,
                ModsDir = hasMods ? mods : null,
                Warning = CursorOptionWarning(dir, name),
            };
            t.PlayerVersionDirs.AddRange(players);
            return t;
        }

        /// <summary>Bloxstrap-style launchers have their own cursor option that would fight ours.</summary>
        static string CursorOptionWarning(string dir, string name)
        {
            try
            {
                var path = Path.Combine(dir, "Settings.json");
                if (!File.Exists(path)) return null;
                var value = Json.Str(Json.Parse(File.ReadAllText(path)), "CursorType");
                if (string.IsNullOrEmpty(value) || value == "0" || value.Equals("Default", StringComparison.OrdinalIgnoreCase)) return null;
                return $"{name}'s own mouse cursor option is on. Set it to Default in {name} so yours shows.";
            }
            catch { return null; }
        }

        static IEnumerable<string> RegistryInstallLocations()
        {
            var found = new List<string>();
            try
            {
                using (var sw = Registry.CurrentUser.OpenSubKey("Software"))
                {
                    foreach (var sub in sw?.GetSubKeyNames() ?? new string[0])
                    {
                        if (sub.IndexOf("strap", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using (var k = sw.OpenSubKey(sub))
                            AddIfDir(found, k?.GetValue("InstallLocation") as string);
                    }
                }
                using (var un = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    foreach (var sub in un?.GetSubKeyNames() ?? new string[0])
                    {
                        using (var k = un.OpenSubKey(sub))
                        {
                            var display = k?.GetValue("DisplayName") as string ?? "";
                            if (display.IndexOf("strap", StringComparison.OrdinalIgnoreCase) >= 0)
                                AddIfDir(found, k.GetValue("InstallLocation") as string);
                        }
                    }
                }
            }
            catch { /* registry is only a hint */ }
            return found;
        }

        static void AddIfDir(List<string> list, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) list.Add(path.TrimEnd('\\'));
        }

        static IEnumerable<string> FindPlayerDirs(string versionsDir)
        {
            try
            {
                if (!Directory.Exists(versionsDir)) return Enumerable.Empty<string>();
                return Directory.GetDirectories(versionsDir)
                    .Where(d => File.Exists(Path.Combine(d, PlayerExe)))
                    .OrderByDescending(Directory.GetLastWriteTimeUtc)
                    .ToList();
            }
            catch { return Enumerable.Empty<string>(); }
        }

        static string Norm(string path)
        {
            try { return Path.GetFullPath(path).TrimEnd('\\'); }
            catch { return path; }
        }
    }
}
