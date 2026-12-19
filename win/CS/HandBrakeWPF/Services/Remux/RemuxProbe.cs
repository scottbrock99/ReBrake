// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxProbe.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Reads stream information with ffprobe.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    public static class RemuxProbe
    {
        public static async Task<RemuxItem> ProbeSourceAsync(string ffprobePath, string sourcePath)
        {
            string json = await RunProbeAsync(ffprobePath, sourcePath);
            return ParseSource(sourcePath, json);
        }

        public static async Task<RemuxTrack> ProbeSubtitleFileAsync(string ffprobePath, string subtitlePath)
        {
            // A VobSub .sub needs its .idx partner to be read.
            if (subtitlePath.EndsWith(".sub", StringComparison.OrdinalIgnoreCase))
            {
                string idx = Path.ChangeExtension(subtitlePath, ".idx");
                if (File.Exists(idx))
                {
                    subtitlePath = idx;
                }
            }

            string json = await RunProbeAsync(ffprobePath, subtitlePath);
            return ParseSubtitleFile(subtitlePath, json);
        }

        public static RemuxItem ParseSource(string sourcePath, string json)
        {
            RemuxItem item = new RemuxItem(sourcePath);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("format", out JsonElement format))
            {
                item.FormatName = Str(format, "format_name");
                if (double.TryParse(Str(format, "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out double secs))
                {
                    item.Duration = TimeSpan.FromSeconds(secs);
                }
            }

            if (root.TryGetProperty("chapters", out JsonElement chapters))
            {
                item.HasChapters = chapters.GetArrayLength() > 0;
            }

            bool firstAudioDefaultSeen = false, firstSubDefaultSeen = false;

            if (root.TryGetProperty("streams", out JsonElement streams))
            {
                foreach (JsonElement s in streams.EnumerateArray())
                {
                    RemuxTrack t = TrackFromStream(s);
                    switch (Str(s, "codec_type"))
                    {
                        case "video":
                            t.Type = RemuxStreamType.Video;
                            t.Include = !t.IsAttachedPicture;
                            t.Details = VideoDetails(s) + (t.IsAttachedPicture ? "  (cover art)" : string.Empty);
                            item.VideoTracks.Add(t);
                            break;
                        case "audio":
                            t.Type = RemuxStreamType.Audio;
                            t.Details = AudioDetails(s);
                            if (t.IsDefault)
                            {
                                if (firstAudioDefaultSeen) t.IsDefault = false;
                                firstAudioDefaultSeen = true;
                            }

                            item.AudioTracks.Add(t);
                            break;
                        case "subtitle":
                            t.Type = RemuxStreamType.Subtitle;
                            t.Details = t.IsImageSubtitle ? "image" : "text";
                            if (t.IsDefault)
                            {
                                if (firstSubDefaultSeen) t.IsDefault = false;
                                firstSubDefaultSeen = true;
                            }

                            item.SubtitleTracks.Add(t);
                            break;
                        case "attachment":
                            t.Type = RemuxStreamType.Attachment;
                            item.Attachments.Add(t);
                            break;
                        default:
                            // data streams (timecode, etc.) are not carried over.
                            break;
                    }
                }
            }

            return item;
        }

        public static RemuxTrack ParseSubtitleFile(string subtitlePath, string json)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            foreach (JsonElement s in doc.RootElement.GetProperty("streams").EnumerateArray())
            {
                if (Str(s, "codec_type") != "subtitle")
                {
                    continue;
                }

                RemuxTrack t = TrackFromStream(s);
                t.Type = RemuxStreamType.Subtitle;
                t.ExternalPath = subtitlePath;
                t.Include = true;
                t.IsDefault = false;
                t.Details = (t.IsImageSubtitle ? "image" : "text") + "  external";
                if (string.IsNullOrEmpty(t.Language) || t.Language == "und")
                {
                    t.Language = GuessLanguageFromFileName(subtitlePath);
                }

                if (Path.GetFileNameWithoutExtension(subtitlePath).Split('.').Any(x => x.Equals("forced", StringComparison.OrdinalIgnoreCase)))
                {
                    t.IsForced = true;
                }

                return t;
            }

            throw new InvalidDataException($"No subtitle stream was found in {Path.GetFileName(subtitlePath)}.");
        }

        /// <summary>
        /// Picks a language from names like "Movie.en.srt", "Movie.eng.forced.srt" or "Movie.English.srt".
        /// </summary>
        public static string GuessLanguageFromFileName(string path)
        {
            string[] parts = Path.GetFileNameWithoutExtension(path).Split('.', '_');
            string[] skip = { "forced", "sdh", "cc", "hi", "default", "full", "signs" };

            // Only look at the trailing tags (Movie.en.forced.srt), not words in the title.
            for (int i = parts.Length - 1; i >= 1; i--)
            {
                if (Array.Exists(skip, x => x.Equals(parts[i], StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                return RemuxLanguages.ToIso639_2(parts[i]) ?? "und";
            }

            return "und";
        }

        private static RemuxTrack TrackFromStream(JsonElement s)
        {
            RemuxTrack t = new RemuxTrack
            {
                StreamIndex = s.TryGetProperty("index", out JsonElement idx) ? idx.GetInt32() : 0,
                Codec = Str(s, "codec_name") ?? "unknown",
            };

            if (s.TryGetProperty("tags", out JsonElement tags))
            {
                foreach (JsonProperty p in tags.EnumerateObject())
                {
                    if (p.Name.Equals("language", StringComparison.OrdinalIgnoreCase)) t.Language = p.Value.GetString();
                    else if (p.Name.Equals("title", StringComparison.OrdinalIgnoreCase)) t.Title = p.Value.GetString();
                    else if (p.Name.Equals("filename", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(t.Title)) t.Title = p.Value.GetString();
                }
            }

            if (string.IsNullOrEmpty(t.Language))
            {
                t.Language = "und";
            }

            if (s.TryGetProperty("disposition", out JsonElement d))
            {
                t.IsDefault = Flag(d, "default");
                t.IsForced = Flag(d, "forced");
                t.IsAttachedPicture = Flag(d, "attached_pic");
            }

            return t;
        }

        private static string VideoDetails(JsonElement s)
        {
            StringBuilder sb = new StringBuilder();
            if (s.TryGetProperty("width", out JsonElement w) && s.TryGetProperty("height", out JsonElement h))
            {
                sb.Append($"{w.GetInt32()}x{h.GetInt32()}");
            }

            string transfer = Str(s, "color_transfer");
            if (transfer == "smpte2084") sb.Append("  HDR10");
            else if (transfer == "arib-std-b67") sb.Append("  HLG");

            string fps = Str(s, "avg_frame_rate");
            if (!string.IsNullOrEmpty(fps) && fps.Contains('/'))
            {
                string[] f = fps.Split('/');
                if (double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                    double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double dd) && dd > 0 && n > 0)
                {
                    sb.Append($"  {(n / dd).ToString("0.###", CultureInfo.InvariantCulture)} fps");
                }
            }

            return sb.ToString();
        }

        private static string AudioDetails(JsonElement s)
        {
            string layout = Str(s, "channel_layout");
            if (string.IsNullOrEmpty(layout) && s.TryGetProperty("channels", out JsonElement ch))
            {
                layout = ch.GetInt32() + " ch";
            }

            string profile = Str(s, "profile");
            return string.IsNullOrEmpty(profile) ? layout : $"{layout}  {profile}";
        }

        private static bool Flag(JsonElement d, string name) => d.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.GetInt32() == 1;

        private static string Str(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out JsonElement v)) return null;
            return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
        }

        /// <summary>How long ffprobe may take to read one file before we give up.</summary>
        public static TimeSpan ProbeTimeout { get; set; } = TimeSpan.FromSeconds(60);

        private static Task<string> RunProbeAsync(string ffprobePath, string file)
        {
            // Run entirely off the UI thread: starting a process can block (antivirus scanning a new exe),
            // and reading a file that isn't local yet (OneDrive, network share) can take a long time.
            return Task.Run(() => RunProbeCoreAsync(ffprobePath, file));
        }

        private static async Task<string> RunProbeCoreAsync(string ffprobePath, string file)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ffprobePath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string a in new[] { "-v", "error", "-print_format", "json", "-show_format", "-show_streams", "-show_chapters", file })
            {
                psi.ArgumentList.Add(a);
            }

            RemuxLog.Write($"probe start: {file}");
            Stopwatch clock = Stopwatch.StartNew();
            using Process p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start ffprobe.");
            p.StandardInput.Close(); // ffprobe never needs input; a closed stdin means it can never wait on it.

            Task<string> stdout = p.StandardOutput.ReadToEndAsync();
            Task<string> stderr = p.StandardError.ReadToEndAsync();

            using (CancellationTokenSource timeout = new CancellationTokenSource(ProbeTimeout))
            {
                try
                {
                    await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    try { p.Kill(true); } catch { /* already gone */ }
                    RemuxLog.Write($"probe TIMEOUT after {clock.Elapsed.TotalSeconds:0}s: {file}");
                    throw new TimeoutException(
                        $"Reading {Path.GetFileName(file)} took longer than {ProbeTimeout.TotalSeconds:0} seconds, so it was skipped. " +
                        "If the file is in OneDrive or on a network drive and isn't fully downloaded, or is still being copied, " +
                        "try again once it's available.");
                }
            }

            string output = await stdout.ConfigureAwait(false);
            string error = await stderr.ConfigureAwait(false);
            RemuxLog.Write($"probe done in {clock.Elapsed.TotalSeconds:0.0}s, exit {p.ExitCode}: {file}" + (string.IsNullOrWhiteSpace(error) ? string.Empty : " | " + error.Trim()));

            if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                throw new InvalidDataException($"Could not read {Path.GetFileName(file)}: {error.Trim()}");
            }

            return output;
        }
    }
}
