using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RobloxCursorChanger.Shared;

namespace RobloxCursorChanger.Core
{
    static class Http
    {
        public static readonly HttpClient Client = Create();

        static HttpClient Create()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"RobloxCursorChanger/{AppInfo.VersionText}");
            return c;
        }
    }

    public sealed class AssetFetchException : Exception
    {
        public AssetFetchException(string message) : base(message) { }
    }

    public sealed class FetchedAsset
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string FilePath { get; set; }
    }

    /// <summary>
    /// Gets a decal or image from Roblox by its ID.
    ///
    /// Why the old version failed: since 2025 Roblox's asset download endpoints
    /// (assetdelivery.roblox.com/v1 and /v2) answer "Authentication required" unless you send a
    /// logged-in cookie or an Open Cloud key. The old code then treated that JSON error as the asset,
    /// picked a random number out of it ("requestId") as the "image ID" and failed.
    ///
    /// The public thumbnails API needs no login and returns the decal/image as a transparent PNG
    /// (up to 700x700), which is far more than a cursor needs.
    /// </summary>
    public static class AssetFetcher
    {
        static readonly Dictionary<int, string> TypeNames = new Dictionary<int, string>
        {
            [1] = "image", [2] = "T-shirt", [3] = "sound", [4] = "mesh", [5] = "script", [8] = "hat",
            [9] = "place", [10] = "model", [11] = "shirt", [12] = "pants", [13] = "decal", [17] = "head",
            [18] = "face", [19] = "gear", [21] = "badge", [24] = "animation", [34] = "game pass",
            [38] = "plugin", [40] = "mesh part", [62] = "video",
        };

        public static long? ParseId(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();
            var patterns = new[]
            {
                @"rbxassetid://(\d+)",
                @"[?&](?:id|assetId)=(\d+)",
                @"/(?:asset|assets|library|catalog|store/asset|marketplace/asset|models|decal)/(\d+)",
                @"^(\d{3,})$",
                @"(\d{5,})",
            };
            foreach (var p in patterns)
            {
                var m = Regex.Match(input, p, RegexOptions.IgnoreCase);
                if (m.Success && long.TryParse(m.Groups[1].Value, out var id) && id > 0) return id;
            }
            return null;
        }

        public static async Task<FetchedAsset> FetchAsync(string input, CancellationToken ct)
        {
            var id = ParseId(input) ?? throw new AssetFetchException("That doesn't look like a Roblox ID. Paste a number like 52611637 or a Creator Store link.");

            string name = $"Asset {id}";
            int? type = null;
            try
            {
                using (var resp = await Http.Client.GetAsync($"https://economy.roblox.com/v2/assets/{id}/details", ct))
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound || resp.StatusCode == HttpStatusCode.BadRequest)
                        throw new AssetFetchException($"Roblox has no asset with the ID {id}.");
                    if (resp.IsSuccessStatusCode)
                    {
                        var info = Json.Parse(await resp.Content.ReadAsStringAsync());
                        name = Json.Str(info, "Name") ?? name;
                        if (int.TryParse(Json.Str(info, "AssetTypeId"), out var t)) type = t;
                    }
                }
            }
            catch (AssetFetchException) { throw; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { /* details are only a nicety; the thumbnail is what matters */ }

            if (type.HasValue && type != 1 && type != 13)
            {
                var what = TypeNames.TryGetValue(type.Value, out var n) ? n : "something else";
                throw new AssetFetchException($"ID {id} is a {what}, not a decal or image. Use a decal or image ID.");
            }

            string imageUrl = null;
            for (int attempt = 0; attempt < 10 && imageUrl == null; attempt++)
            {
                if (attempt > 0) await Task.Delay(1500, ct);
                string json;
                try
                {
                    json = await Http.Client.GetStringAsync(
                        $"https://thumbnails.roblox.com/v1/assets?assetIds={id}&returnPolicy=PlaceHolder&size=512x512&format=Png&isCircular=false");
                }
                catch (HttpRequestException)
                {
                    throw new AssetFetchException("Couldn't reach Roblox. Check your internet and try again.");
                }
                var entry = Json.List(Json.Get(Json.Parse(json), "data")).FirstOrDefault();
                var state = Json.Str(entry, "state");
                switch (state)
                {
                    case "Completed":
                        imageUrl = Json.Str(entry, "imageUrl");
                        break;
                    case "Pending":
                        continue; // Roblox is still making it, try again shortly
                    case "Blocked":
                        throw new AssetFetchException("Roblox moderation hides this image, so it can't be downloaded.");
                    default:
                        throw new AssetFetchException($"Roblox couldn't give a picture for ID {id}. Is it a decal or image?");
                }
            }
            if (imageUrl == null) throw new AssetFetchException("Roblox is still processing that image. Try again in a minute.");

            var bytes = await Http.Client.GetByteArrayAsync(imageUrl);
            ct.ThrowIfCancellationRequested();
            if (!ImageTools.LooksLikeImage(bytes)) throw new AssetFetchException("Roblox sent something that isn't a picture.");

            var dir = Path.Combine(AppInfo.LocalDir, "Downloads");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"asset_{id}.png");
            File.WriteAllBytes(file, bytes);
            return new FetchedAsset { Id = id, Name = name, FilePath = file };
        }
    }

    public sealed class ReleaseInfo
    {
        public Version Version { get; set; }
        public string Tag { get; set; }
        public string PageUrl { get; set; }
        public string SetupUrl { get; set; }
        public string Notes { get; set; }
    }

    /// <summary>Checks this app's GitHub releases for a newer version.</summary>
    public static class UpdateChecker
    {
        public static async Task<ReleaseInfo> GetLatestAsync()
        {
            var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/{AppInfo.RepoOwner}/{AppInfo.RepoName}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using (var resp = await Http.Client.SendAsync(req))
            {
                if (resp.StatusCode == HttpStatusCode.NotFound) return null; // no releases yet
                resp.EnsureSuccessStatusCode();
                var root = Json.Parse(await resp.Content.ReadAsStringAsync());
                var tag = Json.Str(root, "tag_name");
                var version = ParseVersion(tag);
                if (version == null) return null;

                string setup = null;
                foreach (var asset in Json.List(Json.Get(root, "assets")))
                {
                    var name = Json.Str(asset, "name") ?? "";
                    if (name.EndsWith("Setup.exe", StringComparison.OrdinalIgnoreCase))
                        setup = Json.Str(asset, "browser_download_url");
                }
                return new ReleaseInfo
                {
                    Version = version,
                    Tag = tag,
                    PageUrl = Json.Str(root, "html_url") ?? AppInfo.RepoUrl + "/releases",
                    SetupUrl = setup,
                    Notes = Json.Str(root, "body") ?? "",
                };
            }
        }

        public static bool IsNewer(ReleaseInfo info) => info?.Version != null && info.Version > AppInfo.Version;

        public static Version ParseVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            var m = Regex.Match(tag, @"(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            int Part(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            return new Version(Part(1), Part(2), Part(3));
        }

        /// <summary>Downloads the new installer to %TEMP% and returns its path.</summary>
        public static async Task<string> DownloadSetupAsync(ReleaseInfo info)
        {
            var bytes = await Http.Client.GetByteArrayAsync(info.SetupUrl);
            if (bytes.Length < 1024 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                throw new InvalidDataException("The downloaded update isn't a valid program.");
            var path = Path.Combine(Path.GetTempPath(), $"RobloxCursorChangerSetup-{info.Version.ToString(3)}.exe");
            File.WriteAllBytes(path, bytes);
            return path;
        }
    }
}
