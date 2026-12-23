// --------------------------------------------------------------------------------------------------------------------
// <copyright file="ReBrakeInfo.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   ReBrake's own version and its GitHub release update check.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.ReBrake
{
    using System;
    using System.IO;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// ReBrake's version (semantic versioning, independent of HandBrake's) and where releases are published.
    /// Bump <see cref="Version"/> for every release, matching the GitHub tag without the "v".
    /// </summary>
    public static class ReBrakeInfo
    {
        public const string Version = "1.2.0";

        /// <summary>HandBrake version this build is based on (HandBrake's own version number in the GUI project).</summary>
        public static string BasedOnHandBrake
        {
            get
            {
                Version v = typeof(ReBrakeInfo).Assembly.GetName().Version;
                return v == null ? "?" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
        }

        public const string Repository = "scottbrock99/ReBrake";

        public static string ReleasesPage => $"https://github.com/{Repository}/releases";

        public static string LatestReleaseApi => $"https://api.github.com/repos/{Repository}/releases/latest";

        public static string DisplayVersion => $"ReBrake {Version} (based on HandBrake {BasedOnHandBrake})";

        /// <summary>Description on the About page. The HandBrake version is filled in from the build, so it never goes stale.</summary>
        public static string AboutDescription =>
            $"ReBrake is HandBrake {BasedOnHandBrake} with an added lossless Remux mode (Ctrl+R). It is an unofficial build, not supported by the HandBrake Team. "
            + $"Licensed under the GNU GPL v2. New versions: Help > Check for Updates, or github.com/{Repository}/releases.";
    }

    public class ReBrakeUpdateResult
    {
        public bool Success { get; set; }

        public bool IsNewer { get; set; }

        public string LatestVersion { get; set; }

        public string ReleaseUrl { get; set; }

        public string Error { get; set; }
    }

    /// <summary>
    /// Asks GitHub for the latest published (non-draft, non-pre-release) ReBrake release and compares versions.
    /// </summary>
    public static class ReBrakeUpdateChecker
    {
        private static readonly TimeSpan StartupInterval = TimeSpan.FromDays(1);

        public static async Task<ReBrakeUpdateResult> CheckAsync(CancellationToken token = default)
        {
            try
            {
                using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ReBrake", ReBrakeInfo.Version));
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

                using HttpResponseMessage response = await http.GetAsync(ReBrakeInfo.LatestReleaseApi, token);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // No published release yet.
                    return new ReBrakeUpdateResult { Success = true, IsNewer = false, LatestVersion = ReBrakeInfo.Version, ReleaseUrl = ReBrakeInfo.ReleasesPage };
                }

                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync(token);
                return Evaluate(json, ReBrakeInfo.Version);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && token.IsCancellationRequested))
            {
                return new ReBrakeUpdateResult { Success = false, Error = ex.Message };
            }
        }

        /// <summary>Parses GitHub's "latest release" JSON and compares it with <paramref name="currentVersion"/>.</summary>
        public static ReBrakeUpdateResult Evaluate(string json, string currentVersion)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out JsonElement t) ? t.GetString() : null;
            string url = root.TryGetProperty("html_url", out JsonElement u) ? u.GetString() : ReBrakeInfo.ReleasesPage;
            bool prerelease = root.TryGetProperty("prerelease", out JsonElement p) && p.ValueKind == JsonValueKind.True;
            bool draft = root.TryGetProperty("draft", out JsonElement d) && d.ValueKind == JsonValueKind.True;

            Version latest = ParseVersion(tag);
            Version current = ParseVersion(currentVersion);
            bool newer = !prerelease && !draft && latest != null && current != null && latest > current;

            return new ReBrakeUpdateResult
            {
                Success = latest != null,
                IsNewer = newer,
                LatestVersion = latest?.ToString(3) ?? tag,
                ReleaseUrl = url,
                Error = latest == null ? $"Unrecognised release tag '{tag}'." : null,
            };
        }

        /// <summary>"v1.2.3", "1.2.3" or "v1.2" -> Version; anything after a '-' or '+' (pre-release/build) is ignored.</summary>
        public static Version ParseVersion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string s = text.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int cut = s.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) s = s.Substring(0, cut);
            if (!System.Version.TryParse(s, out Version v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        // ---- once-a-day startup check, remembering a version the user chose to skip ----

        public static bool ShouldCheckOnStartup(string stateFile, DateTime nowUtc)
        {
            UpdateState s = LoadState(stateFile);
            return s.LastCheckUtc == null || nowUtc - s.LastCheckUtc.Value >= StartupInterval;
        }

        public static void RecordCheck(string stateFile, DateTime nowUtc)
        {
            UpdateState s = LoadState(stateFile);
            s.LastCheckUtc = nowUtc;
            SaveState(stateFile, s);
        }

        public static bool IsSkipped(string stateFile, string version) =>
            string.Equals(LoadState(stateFile).SkippedVersion, version, StringComparison.OrdinalIgnoreCase);

        public static void Skip(string stateFile, string version)
        {
            UpdateState s = LoadState(stateFile);
            s.SkippedVersion = version;
            SaveState(stateFile, s);
        }

        private static UpdateState LoadState(string file)
        {
            try
            {
                if (File.Exists(file)) return JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(file)) ?? new UpdateState();
            }
            catch
            {
                // corrupt or unreadable: start fresh
            }

            return new UpdateState();
        }

        private static void SaveState(string file, UpdateState s)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, JsonSerializer.Serialize(s));
            }
            catch
            {
                // best effort
            }
        }

        public class UpdateState
        {
            public DateTime? LastCheckUtc { get; set; }

            public string SkippedVersion { get; set; }
        }
    }
}
