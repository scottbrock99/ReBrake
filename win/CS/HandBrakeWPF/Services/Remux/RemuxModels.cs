// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxModels.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Data models for the Remux feature (stream copy without re-encoding).
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Runtime.CompilerServices;

    public abstract class RemuxObservable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            this.OnPropertyChanged(name);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public enum RemuxStreamType
    {
        Video,
        Audio,
        Subtitle,
        Attachment,
        Data
    }

    public enum RemuxContainer
    {
        MKV,
        MP4,
        M4V,
        MOV,
        TS
    }

    public enum RemuxStatus
    {
        Ready,
        Waiting,
        Running,
        Done,
        DoneWithWarnings,
        Failed,
        Cancelled
    }

    /// <summary>
    /// A stream inside the source file, or an external subtitle file.
    /// </summary>
    public class RemuxTrack : RemuxObservable
    {
        private bool include = true;
        private string language;
        private string title;
        private bool isDefault;
        private bool isForced;

        public RemuxStreamType Type { get; set; }

        /// <summary>Absolute stream index inside its input file (0 for an external subtitle file).</summary>
        public int StreamIndex { get; set; }

        public string Codec { get; set; }

        public string Details { get; set; }

        public bool IsAttachedPicture { get; set; }

        /// <summary>Path of an external subtitle file, or null for streams of the source file.</summary>
        public string ExternalPath { get; set; }

        public bool IsExternal => !string.IsNullOrEmpty(this.ExternalPath);

        public bool IsImageSubtitle => RemuxCodecs.IsImageSubtitle(this.Codec);

        public bool Include { get => this.include; set => this.Set(ref this.include, value); }

        public string Language
        {
            get => this.language;
            set
            {
                if (this.Set(ref this.language, value))
                {
                    this.OnPropertyChanged(nameof(this.LanguageChoices));
                }
            }
        }

        /// <summary>Language codes for the drop-down: the common list, plus this track's own code if it isn't in it.</summary>
        public IReadOnlyList<string> LanguageChoices
        {
            get
            {
                IReadOnlyList<string> codes = RemuxLanguages.Codes;
                if (string.IsNullOrWhiteSpace(this.language) || codes.Contains(this.language, StringComparer.OrdinalIgnoreCase))
                {
                    return codes;
                }

                List<string> list = new List<string> { this.language };
                list.AddRange(codes);
                return list;
            }
        }

        public string Title { get => this.title; set => this.Set(ref this.title, value); }

        public bool IsDefault { get => this.isDefault; set => this.Set(ref this.isDefault, value); }

        public bool IsForced { get => this.isForced; set => this.Set(ref this.isForced, value); }

        public string DisplayName
        {
            get
            {
                string name = this.IsExternal ? Path.GetFileName(this.ExternalPath) : $"#{this.StreamIndex}";
                return $"{name}  {this.Codec}{(string.IsNullOrEmpty(this.Details) ? string.Empty : "  " + this.Details)}";
            }
        }
    }

    /// <summary>
    /// One source file in the remux queue.
    /// </summary>
    public class RemuxItem : RemuxObservable
    {
        private RemuxStatus status = RemuxStatus.Ready;
        private double progress;
        private string message;
        private string outputPath;

        public RemuxItem(string sourcePath)
        {
            this.SourcePath = sourcePath;
            this.WatchIncludes(this.AudioTracks, nameof(this.AllAudioIncluded));
            this.WatchIncludes(this.SubtitleTracks, nameof(this.AllSubtitlesIncluded));
        }

        /// <summary>True if every audio track is kept, false if none, null if some (drives the header checkbox).</summary>
        public bool? AllAudioIncluded
        {
            get => AllState(this.AudioTracks);
            set => SetAll(this.AudioTracks, value);
        }

        public string AllAudioLabel => this.AllAudioIncluded == false ? "Select all" : "Deselect all";

        /// <summary>True if every subtitle is kept, false if none, null if some (drives the header checkbox).</summary>
        public bool? AllSubtitlesIncluded
        {
            get => AllState(this.SubtitleTracks);
            set => SetAll(this.SubtitleTracks, value);
        }

        public string AllSubtitlesLabel => this.AllSubtitlesIncluded == false ? "Select all" : "Deselect all";

        private static bool? AllState(ICollection<RemuxTrack> tracks)
        {
            if (tracks.Count == 0) return false;
            int kept = tracks.Count(t => t.Include);
            return kept == tracks.Count ? true : kept == 0 ? false : (bool?)null;
        }

        /// <summary>
        /// Header checkbox click. From the mixed state one click clears everything (like Gmail);
        /// Windows checkboxes would otherwise jump from mixed to all ticked.
        /// </summary>
        private static void SetAll(ICollection<RemuxTrack> tracks, bool? value)
        {
            bool include = AllState(tracks) == null ? false : (value ?? true);
            foreach (RemuxTrack t in tracks) t.Include = include;
        }

        private void WatchIncludes(ObservableCollection<RemuxTrack> tracks, string property)
        {
            PropertyChangedEventHandler onTrack = (s, e) =>
            {
                if (e.PropertyName == nameof(RemuxTrack.Include)) { this.OnPropertyChanged(property); this.OnPropertyChanged(LabelOf(property)); }
            };

            tracks.CollectionChanged += (s, e) =>
            {
                if (e.NewItems != null) foreach (RemuxTrack t in e.NewItems) t.PropertyChanged += onTrack;
                if (e.OldItems != null) foreach (RemuxTrack t in e.OldItems) t.PropertyChanged -= onTrack;
                this.OnPropertyChanged(property);
                this.OnPropertyChanged(LabelOf(property));
            };
        }

        private static string LabelOf(string property) => property == nameof(AllAudioIncluded) ? nameof(AllAudioLabel) : nameof(AllSubtitlesLabel);

        public string SourcePath { get; }

        public string FileName => Path.GetFileName(this.SourcePath);

        public string FormatName { get; set; }

        public TimeSpan Duration { get; set; }

        public bool HasChapters { get; set; }

        public ObservableCollection<RemuxTrack> VideoTracks { get; } = new ObservableCollection<RemuxTrack>();

        public ObservableCollection<RemuxTrack> AudioTracks { get; } = new ObservableCollection<RemuxTrack>();

        /// <summary>Subtitle streams of the source followed by external subtitle files.</summary>
        public ObservableCollection<RemuxTrack> SubtitleTracks { get; } = new ObservableCollection<RemuxTrack>();

        public List<RemuxTrack> Attachments { get; } = new List<RemuxTrack>();

        public RemuxStatus Status { get => this.status; set { this.Set(ref this.status, value); this.OnPropertyChanged(nameof(this.StatusText)); } }

        public double Progress { get => this.progress; set => this.Set(ref this.progress, value); }

        public string Message { get => this.message; set => this.Set(ref this.message, value); }

        public string OutputPath { get => this.outputPath; set => this.Set(ref this.outputPath, value); }

        public string StatusText
        {
            get
            {
                switch (this.Status)
                {
                    case RemuxStatus.DoneWithWarnings: return "Done (see notes)";
                    default: return this.Status.ToString();
                }
            }
        }

        public string Summary => $"{this.VideoTracks.Count} video, {this.AudioTracks.Count} audio, {this.SubtitleTracks.Count} subtitle  ·  {this.Duration:hh\\:mm\\:ss}";

        public void RefreshSummary()
        {
            this.OnPropertyChanged(nameof(this.Summary));
        }
    }

    public class RemuxOptions
    {
        public RemuxContainer Container { get; set; } = RemuxContainer.MKV;

        /// <summary>Null or empty = same folder as each source.</summary>
        public string OutputFolder { get; set; }

        public bool Overwrite { get; set; }

        public bool KeepChapters { get; set; } = true;

        public bool KeepMetadata { get; set; } = true;

        public bool KeepAttachments { get; set; } = true;

        public bool FastStart { get; set; } = true;

        public string FileNameSuffix { get; set; } = string.Empty;
    }

    public static class RemuxCodecs
    {
        private static readonly HashSet<string> ImageSubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "hdmv_pgs_subtitle", "dvd_subtitle", "dvb_subtitle", "xsub", "dvb_teletext"
        };

        private static readonly HashSet<string> TextSubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "subrip", "srt", "ass", "ssa", "mov_text", "webvtt", "text", "microdvd", "subviewer", "subviewer1", "sami", "realtext", "jacosub", "mpl2", "pjs", "vplayer", "stl", "eia_608"
        };

        public static bool IsImageSubtitle(string codec) => codec != null && ImageSubs.Contains(codec);

        public static bool IsTextSubtitle(string codec) => codec != null && TextSubs.Contains(codec);

        public static string Extension(RemuxContainer c)
        {
            switch (c)
            {
                case RemuxContainer.MP4: return ".mp4";
                case RemuxContainer.M4V: return ".m4v";
                case RemuxContainer.MOV: return ".mov";
                case RemuxContainer.TS: return ".ts";
                default: return ".mkv";
            }
        }

        public static bool IsMp4Family(RemuxContainer c) => c == RemuxContainer.MP4 || c == RemuxContainer.M4V || c == RemuxContainer.MOV;

        /// <summary>Subtitle file extensions accepted when adding an external subtitle.</summary>
        public static readonly string[] SubtitleFileExtensions = { ".srt", ".ass", ".ssa", ".vtt", ".sup", ".idx", ".sub", ".smi", ".ttml" };
    }
}
