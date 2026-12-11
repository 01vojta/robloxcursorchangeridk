using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Core
{
    public sealed class ApplyReport
    {
        public int FilesWritten { get; set; }
        public List<string> Targets { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Writes cursor PNGs into Roblox. For bootstrappers it also writes into their Modifications folder,
    /// which they copy into every new Roblox version, so the cursors survive updates on their own.
    /// The official Roblox has no such folder, so the background helper re-applies after each update.
    /// </summary>
    public static class CursorApplier
    {
        static string AppliedDir => Path.Combine(AppInfo.LocalDir, "Applied");
        static string BackupRoot => Path.Combine(AppInfo.LocalDir, "Backups");

        public static bool HasApplied =>
            Directory.Exists(AppliedDir) && Directory.EnumerateFiles(AppliedDir, "*.png").Any();

        /// <summary>Applies the given cursors. Slots missing from <paramref name="pngs"/> go back to Roblox's default.</summary>
        public static ApplyReport Apply(IDictionary<string, byte[]> pngs, IEnumerable<LaunchTarget> targets)
        {
            var report = new ApplyReport();
            var state = AppState.Load();
            foreach (var data in pngs.Values) state.Remember(FileUtil.Hash(data));
            state.Save(); // remember before writing, so a crash halfway never mistakes our files for originals

            SaveApplied(pngs);
            foreach (var t in targets) ApplyToTarget(t, pngs, state, report, reapply: false);
            state.Save();
            return report;
        }

        /// <summary>Puts the last applied set back wherever it went missing (e.g. after a Roblox update).</summary>
        public static ApplyReport Reapply(IEnumerable<LaunchTarget> targets)
        {
            var report = new ApplyReport();
            var pngs = LoadApplied();
            if (pngs.Count == 0) return report;
            var state = AppState.Load();
            foreach (var t in targets) ApplyToTarget(t, pngs, state, report, reapply: true);
            state.Save();
            return report;
        }

        public static ApplyReport RestoreDefaults(IEnumerable<LaunchTarget> targets)
        {
            var report = Apply(new Dictionary<string, byte[]>(), targets);
            try { if (Directory.Exists(AppliedDir)) Directory.Delete(AppliedDir, true); } catch { }
            return report;
        }

        static void ApplyToTarget(LaunchTarget t, IDictionary<string, byte[]> pngs, AppState state, ApplyReport report, bool reapply)
        {
            int before = report.FilesWritten, errorsBefore = report.Errors.Count;

            if (t.ModsDir != null)
            {
                foreach (var slot in CursorSlot.All)
                {
                    var path = Path.Combine(t.ModsDir, slot.RelativePath);
                    Try(report, t, () =>
                    {
                        if (pngs.TryGetValue(slot.Key, out var data))
                        {
                            if (WriteIfDifferent(path, data)) report.FilesWritten++;
                        }
                        else if (!reapply && File.Exists(path) && state.IsOurs(FileUtil.HashFile(path)))
                        {
                            File.Delete(path); // only ever remove files we put there
                            report.FilesWritten++;
                        }
                    });
                }
            }

            foreach (var versionDir in t.PlayerVersionDirs)
            {
                Try(report, t, () => BackupOriginals(versionDir, state));
                foreach (var slot in CursorSlot.All)
                {
                    var path = Path.Combine(versionDir, slot.RelativePath);
                    Try(report, t, () =>
                    {
                        if (pngs.TryGetValue(slot.Key, out var data))
                        {
                            if (WriteIfDifferent(path, data)) report.FilesWritten++;
                        }
                        else if (!reapply && RestoreOriginal(versionDir, slot, state))
                        {
                            report.FilesWritten++;
                        }
                    });
                }
            }

            if (report.FilesWritten > before || (!reapply && report.Errors.Count == errorsBefore))
                report.Targets.Add(t.Name);
        }

        static void Try(ApplyReport report, LaunchTarget t, Action action)
        {
            try { action(); }
            catch (UnauthorizedAccessException) { AddError(report, $"{t.Name}: Windows blocked writing there. Close Roblox and try again."); }
            catch (IOException ex) { AddError(report, $"{t.Name}: {ex.Message}"); }
            catch (Exception ex) { AddError(report, $"{t.Name}: {ex.Message}"); }
        }

        static void AddError(ApplyReport report, string message)
        {
            if (!report.Errors.Contains(message)) report.Errors.Add(message);
        }

        static bool WriteIfDifferent(string path, byte[] data)
        {
            if (File.Exists(path) && FileUtil.HashFile(path) == FileUtil.Hash(data)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, data);
            return true;
        }

        /// <summary>Saves Roblox's own cursors from a version folder the first time we touch it.</summary>
        static void BackupOriginals(string versionDir, AppState state)
        {
            var dir = Path.Combine(BackupRoot, Path.GetFileName(versionDir));
            var marker = Path.Combine(dir, ".done");
            if (File.Exists(marker)) return;
            Directory.CreateDirectory(dir);
            foreach (var slot in CursorSlot.All)
            {
                var src = Path.Combine(versionDir, slot.RelativePath);
                if (File.Exists(src) && !state.IsOurs(FileUtil.HashFile(src)))
                    File.Copy(src, Path.Combine(dir, slot.Key + ".png"), true);
            }
            File.WriteAllText(marker, DateTime.UtcNow.ToString("o"));
        }

        static bool RestoreOriginal(string versionDir, CursorSlot slot, AppState state)
        {
            var path = Path.Combine(versionDir, slot.RelativePath);
            if (File.Exists(path) && !state.IsOurs(FileUtil.HashFile(path))) return false; // already Roblox's (or not ours)

            var backup = FindBackup(Path.GetFileName(versionDir), slot.Key);
            if (backup == null)
            {
                // No copy of the original anywhere: removing our file is still better than leaving it.
                if (File.Exists(path)) { File.Delete(path); return true; }
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(backup, path, true);
            return true;
        }

        /// <summary>
        /// Roblox's own picture for a cursor, read from this PC (never shipped with the app): the newest backup
        /// we made, or else the file in an installed Roblox version that we haven't replaced. Null if none found.
        /// </summary>
        public static string FindOriginal(CursorSlot slot, IEnumerable<LaunchTarget> targets)
        {
            try
            {
                if (Directory.Exists(BackupRoot))
                {
                    var backup = Directory.GetDirectories(BackupRoot)
                        .Select(d => Path.Combine(d, slot.Key + ".png"))
                        .Where(File.Exists)
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .FirstOrDefault();
                    if (backup != null) return backup;
                }
                var state = AppState.Load();
                foreach (var t in targets)
                    foreach (var dir in t.PlayerVersionDirs)
                    {
                        var path = Path.Combine(dir, slot.RelativePath);
                        if (File.Exists(path) && !state.IsOurs(FileUtil.HashFile(path))) return path;
                    }
            }
            catch { }
            return null;
        }

        static string FindBackup(string versionName, string key)
        {
            var exact = Path.Combine(BackupRoot, versionName, key + ".png");
            if (File.Exists(exact)) return exact;
            if (!Directory.Exists(BackupRoot)) return null;
            return Directory.GetDirectories(BackupRoot)
                .Select(d => Path.Combine(d, key + ".png"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        static Dictionary<string, byte[]> LoadApplied()
        {
            var result = new Dictionary<string, byte[]>();
            if (!Directory.Exists(AppliedDir)) return result;
            foreach (var slot in CursorSlot.All)
            {
                var path = Path.Combine(AppliedDir, slot.Key + ".png");
                if (File.Exists(path)) result[slot.Key] = File.ReadAllBytes(path);
            }
            return result;
        }

        static void SaveApplied(IDictionary<string, byte[]> pngs)
        {
            Directory.CreateDirectory(AppliedDir);
            foreach (var old in Directory.GetFiles(AppliedDir, "*.png")) File.Delete(old);
            foreach (var kv in pngs) File.WriteAllBytes(Path.Combine(AppliedDir, kv.Key + ".png"), kv.Value);
        }
    }
}
