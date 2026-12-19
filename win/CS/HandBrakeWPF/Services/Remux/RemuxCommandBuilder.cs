// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxCommandBuilder.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Turns a RemuxItem + RemuxOptions into an FFmpeg stream-copy command line.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;

    public class RemuxPlan
    {
        public List<string> Arguments { get; } = new List<string>();

        public List<string> Warnings { get; } = new List<string>();

        public string OutputPath { get; set; }

        public bool HasOutputStreams { get; set; }
    }

    public static class RemuxCommandBuilder
    {
        public static bool IsPlainTextSubtitleFile(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".srt" || ext == ".ass" || ext == ".ssa" || ext == ".smi" || ext == ".vtt" || ext == ".sub";
        }

        public static bool IsUtf8File(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
                {
                    return true; // UTF-16 with BOM: FFmpeg detects it itself.
                }

                new System.Text.UTF8Encoding(false, true).GetString(bytes);
                return true;
            }
            catch (System.Text.DecoderFallbackException)
            {
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        public static RemuxPlan Build(RemuxItem item, RemuxOptions options, Func<string, bool> fileExists = null, Func<string, bool> isUtf8 = null)
        {
            fileExists ??= File.Exists;
            RemuxPlan plan = new RemuxPlan();
            RemuxContainer c = options.Container;
            bool mp4 = RemuxCodecs.IsMp4Family(c);
            bool mkv = c == RemuxContainer.MKV;
            bool ts = c == RemuxContainer.TS;

            plan.OutputPath = ChooseOutputPath(item, options, fileExists);

            List<string> a = plan.Arguments;
            a.AddRange(new[] { "-hide_banner", "-nostdin", "-loglevel", "warning" });
            a.Add(options.Overwrite ? "-y" : "-n");

            string fmt = item.FormatName ?? string.Empty;
            if (fmt.Contains("avi") || fmt.Contains("mpeg"))
            {
                a.AddRange(new[] { "-fflags", "+genpts" });
            }

            a.AddRange(new[] { "-i", item.SourcePath });

            // External subtitle files become extra inputs, numbered from 1.
            Dictionary<RemuxTrack, int> inputOf = new Dictionary<RemuxTrack, int>();
            int nextInput = 1;
            foreach (RemuxTrack t in item.SubtitleTracks.Where(t => t.Include && t.IsExternal))
            {
                if (SubtitleCodecFor(t, c) == null)
                {
                    continue; // will be warned about below
                }

                if (IsPlainTextSubtitleFile(t.ExternalPath) && !(isUtf8 ?? IsUtf8File)(t.ExternalPath))
                {
                    // Older SRT files are often Windows-1252 (accented letters); FFmpeg assumes UTF-8.
                    a.AddRange(new[] { "-sub_charenc", "CP1252" });
                }

                a.AddRange(new[] { "-i", t.ExternalPath });
                inputOf[t] = nextInput++;
            }

            List<string> maps = new List<string>();
            List<string> perStream = new List<string>();

            // ---- Video ----
            int vOut = 0;
            foreach (RemuxTrack t in item.VideoTracks.Where(t => t.Include))
            {
                if (t.IsAttachedPicture && ts)
                {
                    plan.Warnings.Add($"Cover art (#{t.StreamIndex}) was left out: TS can't hold it.");
                    continue;
                }

                maps.AddRange(new[] { "-map", $"0:{t.StreamIndex}" });
                if (mp4 && !t.IsAttachedPicture && t.Codec == "hevc")
                {
                    perStream.AddRange(new[] { $"-tag:v:{vOut}", "hvc1" });
                }

                vOut++;
            }

            // ---- Audio ----
            int aOut = 0;
            List<RemuxTrack> audio = item.AudioTracks.Where(t => t.Include).ToList();
            foreach (RemuxTrack t in audio)
            {
                maps.AddRange(new[] { "-map", $"0:{t.StreamIndex}" });
                AddTrackMetadata(perStream, "a", aOut, t);
                aOut++;
            }

            // ---- Subtitles ----
            int sOut = 0;
            bool anyStyledToMovText = false;
            foreach (RemuxTrack t in item.SubtitleTracks.Where(t => t.Include))
            {
                string codec = SubtitleCodecFor(t, c);
                if (codec == null)
                {
                    plan.Warnings.Add($"Subtitle {Label(t)} was left out: {c} can't hold {(t.IsImageSubtitle ? "image-based" : t.Codec)} subtitles. Use MKV to keep it.");
                    continue;
                }

                string input = t.IsExternal ? $"{inputOf[t]}:{t.StreamIndex}" : $"0:{t.StreamIndex}";
                maps.AddRange(new[] { "-map", input });
                perStream.AddRange(new[] { $"-c:s:{sOut}", codec });
                if (codec == "mov_text" && (t.Codec == "ass" || t.Codec == "ssa"))
                {
                    anyStyledToMovText = true;
                }

                AddTrackMetadata(perStream, "s", sOut, t);
                sOut++;
            }

            if (anyStyledToMovText)
            {
                plan.Warnings.Add("ASS/SSA styling (fonts, positions, colours) is lost when converting to MP4 text subtitles.");
            }

            // ---- Attachments (fonts etc.) ----
            if (mkv && options.KeepAttachments && fmt.Contains("matroska"))
            {
                foreach (RemuxTrack t in item.Attachments)
                {
                    maps.AddRange(new[] { "-map", $"0:{t.StreamIndex}" });
                }
            }

            plan.HasOutputStreams = vOut + aOut + sOut > 0;

            a.AddRange(maps);
            a.AddRange(new[] { "-c", "copy" });
            a.AddRange(perStream);

            a.AddRange(new[] { "-map_metadata", options.KeepMetadata ? "0" : "-1" });
            a.AddRange(new[] { "-map_chapters", options.KeepChapters ? "0" : "-1" });

            if (mp4)
            {
                // Allows TrueHD and other "experimental" MP4 mappings.
                a.AddRange(new[] { "-strict", "experimental" });
                if (options.FastStart)
                {
                    a.AddRange(new[] { "-movflags", "+faststart" });
                }
            }

            if (options.KeepChapters && item.HasChapters && ts)
            {
                plan.Warnings.Add("TS files can't store chapters; they were dropped.");
            }

            a.AddRange(new[] { "-max_muxing_queue_size", "4096" });
            a.AddRange(new[] { "-progress", "pipe:1", "-nostats" });
            a.Add(plan.OutputPath);

            return plan;
        }

        /// <summary>
        /// Codec to use for a subtitle in the given container ("copy", a conversion target), or null if it can't go in.
        /// </summary>
        public static string SubtitleCodecFor(RemuxTrack t, RemuxContainer c)
        {
            string codec = t.Codec ?? string.Empty;
            bool image = RemuxCodecs.IsImageSubtitle(codec);

            if (c == RemuxContainer.MKV)
            {
                switch (codec)
                {
                    case "subrip":
                    case "ass":
                    case "ssa":
                    case "webvtt":
                    case "hdmv_pgs_subtitle":
                    case "dvd_subtitle":
                    case "dvb_subtitle":
                        return "copy";
                }

                if (RemuxCodecs.IsTextSubtitle(codec))
                {
                    return "srt"; // mov_text, microdvd, sami... -> SRT
                }

                return null;
            }

            if (RemuxCodecs.IsMp4Family(c))
            {
                if (codec == "mov_text") return "copy";
                if (RemuxCodecs.IsTextSubtitle(codec) && codec != "eia_608") return "mov_text";
                return null;
            }

            // TS
            if (codec == "dvb_subtitle" || codec == "dvb_teletext") return "copy";
            return null;
        }

        public static string ChooseOutputPath(RemuxItem item, RemuxOptions options, Func<string, bool> fileExists)
        {
            string folder = string.IsNullOrWhiteSpace(options.OutputFolder) ? Path.GetDirectoryName(item.SourcePath) : options.OutputFolder;
            string baseName = Path.GetFileNameWithoutExtension(item.SourcePath) + (options.FileNameSuffix ?? string.Empty);
            string ext = RemuxCodecs.Extension(options.Container);
            string candidate = Path.Combine(folder, baseName + ext);

            // Never write over the source itself.
            if (SamePath(candidate, item.SourcePath))
            {
                baseName += " (remux)";
                candidate = Path.Combine(folder, baseName + ext);
            }

            if (options.Overwrite)
            {
                return candidate;
            }

            int n = 1;
            while (fileExists(candidate) || SamePath(candidate, item.SourcePath))
            {
                candidate = Path.Combine(folder, $"{baseName} ({n++}){ext}");
            }

            return candidate;
        }

        private static void AddTrackMetadata(List<string> args, string type, int outIndex, RemuxTrack t)
        {
            string lang = string.IsNullOrWhiteSpace(t.Language) ? "und" : t.Language.Trim();
            args.AddRange(new[] { $"-metadata:s:{type}:{outIndex}", $"language={lang}" });
            if (!string.IsNullOrEmpty(t.Title))
            {
                args.AddRange(new[] { $"-metadata:s:{type}:{outIndex}", $"title={t.Title ?? string.Empty}" });
            }

            List<string> flags = new List<string>();
            if (t.IsDefault) flags.Add("default");
            if (t.IsForced) flags.Add("forced");
            args.AddRange(new[] { $"-disposition:{type}:{outIndex}", flags.Count == 0 ? "0" : string.Join("+", flags) });
        }

        private static string Label(RemuxTrack t) => t.IsExternal ? Path.GetFileName(t.ExternalPath) : $"#{t.StreamIndex} ({t.Language})";

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
