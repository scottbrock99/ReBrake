// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxViewModel.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   ReBrake: lossless remux window (container change, track selection, external subtitles, batch queue).
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.ViewModels
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Windows;
    using System.Windows.Input;

    using HandBrakeWPF.Services.Remux;

    using Microsoft.Win32;

    public class RemuxViewModel : ViewModelBase
    {
        private static readonly string[] VideoExtensions =
        {
            ".mkv", ".mp4", ".m4v", ".mov", ".avi", ".ts", ".m2ts", ".mts", ".mpg", ".mpeg", ".vob", ".webm", ".wmv", ".flv", ".3gp", ".ogv", ".divx"
        };

        private RemuxItem selectedItem;
        private RemuxTrack selectedSubtitle;
        private RemuxContainer container = RemuxContainer.MKV;
        private string outputFolder = string.Empty;
        private bool overwrite;
        private bool keepChapters = true;
        private bool keepAttachments = true;
        private bool fastStart = true;
        private bool autoAddSidecarSubtitles = false;
        private bool englishSubtitlesOnly = true;
        private bool isRunning;
        private string statusText = "Add video files to start. Nothing is re-encoded, so remuxing takes about as long as copying the file.";
        private string audioLanguages = string.Empty;
        private string subtitleRule = SubtitleRuleAll;
        private string subtitleLanguages = string.Empty;
        private CancellationTokenSource cancellation;

        public const string SubtitleRuleAll = "Keep all subtitles";
        public const string SubtitleRuleNone = "No subtitles";
        public const string SubtitleRuleLanguages = "Only these languages:";

        public RemuxViewModel()
        {
            this.Title = "ReBrake - Remux";

            this.AddFilesCommand = new DelegateCommand(_ => this.AddFiles(), _ => !this.IsRunning);
            this.AddFolderCommand = new DelegateCommand(_ => this.AddFolder(), _ => !this.IsRunning);
            this.RemoveItemCommand = new DelegateCommand(p => this.RemoveItem(p as RemuxItem ?? this.SelectedItem), _ => !this.IsRunning);
            this.ClearFinishedCommand = new DelegateCommand(_ => this.ClearFinished(), _ => !this.IsRunning);
            this.AddSubtitleCommand = new DelegateCommand(_ => this.AddSubtitleFiles(), _ => this.SelectedItem != null && !this.IsRunning);
            this.RemoveSubtitleCommand = new DelegateCommand(p => this.RemoveSubtitle(p as RemuxTrack), _ => !this.IsRunning);
            this.SelectAllSubtitlesCommand = new DelegateCommand(_ => this.SetAllSubtitles(true), _ => this.SelectedItem != null);
            this.SelectNoSubtitlesCommand = new DelegateCommand(_ => this.SetAllSubtitles(false), _ => this.SelectedItem != null);
            this.ApplyRulesCommand = new DelegateCommand(_ => this.ApplyRules(), _ => this.Items.Count > 0 && !this.IsRunning);
            this.BrowseOutputCommand = new DelegateCommand(_ => this.BrowseOutput());
            this.OpenOutputCommand = new DelegateCommand(p => this.OpenOutput(p as RemuxItem ?? this.SelectedItem));
            this.StartCommand = new DelegateCommand(async _ => await this.StartAsync(), _ => !this.IsRunning && this.Items.Any(i => IsQueued(i.Status)));
            this.StopCommand = new DelegateCommand(_ => this.cancellation?.Cancel(), _ => this.IsRunning);

            this.Items.CollectionChanged += (s, e) =>
            {
                this.OnPropertyChanged(nameof(this.HasItems));
                this.OnPropertyChanged(nameof(this.PositionText));
                this.OnPropertyChanged(nameof(this.StartButtonText));
            };
        }

        private double overallProgress;

        public bool HasItems => this.Items.Count > 0;

        public string PositionText => this.Items.Count > 1 && this.SelectedItem != null
            ? $"{this.Items.IndexOf(this.SelectedItem) + 1} of {this.Items.Count}"
            : string.Empty;

        public string StartButtonText => this.Items.Count > 1 ? $"▶  Remux All ({this.Items.Count})" : "▶  Start Remux";

        public double OverallProgress { get => this.overallProgress; set { this.overallProgress = value; this.OnPropertyChanged(nameof(this.OverallProgress)); } }

        /// <summary>
        /// Makes the list match the file(s) opened in HandBrake's main window. Files already in the list keep their
        /// track choices; files that are no longer open are dropped. Does nothing while a remux is running.
        /// </summary>
        public async Task SetSourcesAsync(IList<string> paths, string selectPath)
        {
            if (this.IsRunning)
            {
                return;
            }

            HashSet<string> wanted = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            foreach (RemuxItem stale in this.Items.Where(i => !wanted.Contains(i.SourcePath)).ToList())
            {
                this.Items.Remove(stale);
            }

            List<string> missing = paths.Where(p => !this.Items.Any(i => string.Equals(i.SourcePath, p, StringComparison.OrdinalIgnoreCase))).ToList();
            if (missing.Count > 0)
            {
                await this.AddPathsAsync(missing);
            }

            RemuxItem select = this.Items.FirstOrDefault(i => string.Equals(i.SourcePath, selectPath, StringComparison.OrdinalIgnoreCase))
                               ?? this.Items.FirstOrDefault();
            this.SelectedItem = select;
        }

        public ObservableCollection<RemuxItem> Items { get; } = new ObservableCollection<RemuxItem>();

        public IEnumerable<RemuxContainer> Containers => Enum.GetValues(typeof(RemuxContainer)).Cast<RemuxContainer>();

        public IReadOnlyList<string> LanguageCodes => RemuxLanguages.Codes;

        public IEnumerable<string> SubtitleRules => new[] { SubtitleRuleAll, SubtitleRuleNone, SubtitleRuleLanguages };

        public ICommand AddFilesCommand { get; }

        public ICommand AddFolderCommand { get; }

        public ICommand RemoveItemCommand { get; }

        public ICommand ClearFinishedCommand { get; }

        public ICommand AddSubtitleCommand { get; }

        public ICommand RemoveSubtitleCommand { get; }

        public ICommand SelectAllSubtitlesCommand { get; }

        public ICommand SelectNoSubtitlesCommand { get; }

        public ICommand ApplyRulesCommand { get; }

        public ICommand BrowseOutputCommand { get; }

        public ICommand OpenOutputCommand { get; }

        public ICommand StartCommand { get; }

        public ICommand StopCommand { get; }

        public RemuxItem SelectedItem
        {
            get => this.selectedItem;
            set
            {
                this.selectedItem = value;
                this.OnPropertyChanged(nameof(this.SelectedItem));
                this.OnPropertyChanged(nameof(this.HasSelection));
                this.OnPropertyChanged(nameof(this.PositionText));
                CommandManager.InvalidateRequerySuggested();
            }
        }

        public bool HasSelection => this.SelectedItem != null;

        public RemuxTrack SelectedSubtitle
        {
            get => this.selectedSubtitle;
            set { this.selectedSubtitle = value; this.OnPropertyChanged(nameof(this.SelectedSubtitle)); }
        }

        public RemuxContainer Container
        {
            get => this.container;
            set
            {
                this.container = value;
                this.OnPropertyChanged(nameof(this.Container));
                this.OnPropertyChanged(nameof(this.IsMp4Output));
                this.OnPropertyChanged(nameof(this.ContainerHint));
            }
        }

        public bool IsMp4Output => RemuxCodecs.IsMp4Family(this.Container);

        public string ContainerHint
        {
            get
            {
                switch (this.Container)
                {
                    case RemuxContainer.MKV: return "Holds everything: any audio, image (PGS/VobSub) and styled subtitles, fonts, chapters.";
                    case RemuxContainer.TS: return "Broadcast format. Text and Blu-ray subtitles and chapters can't be kept.";
                    default: return "Best for Apple, TVs and phones. Text subtitles are converted to MP4 text; image subtitles (PGS/VobSub) can't be kept.";
                }
            }
        }

        public string OutputFolder { get => this.outputFolder; set { this.outputFolder = value; this.OnPropertyChanged(nameof(this.OutputFolder)); } }

        public bool Overwrite { get => this.overwrite; set { this.overwrite = value; this.OnPropertyChanged(nameof(this.Overwrite)); } }

        public bool KeepChapters { get => this.keepChapters; set { this.keepChapters = value; this.OnPropertyChanged(nameof(this.KeepChapters)); } }

        public bool KeepAttachments { get => this.keepAttachments; set { this.keepAttachments = value; this.OnPropertyChanged(nameof(this.KeepAttachments)); } }

        public bool FastStart { get => this.fastStart; set { this.fastStart = value; this.OnPropertyChanged(nameof(this.FastStart)); } }

        public bool AutoAddSidecarSubtitles { get => this.autoAddSidecarSubtitles; set { this.autoAddSidecarSubtitles = value; this.OnPropertyChanged(nameof(this.AutoAddSidecarSubtitles)); } }

        /// <summary>
        /// Untick every subtitle that is tagged with a language other than English.
        /// Untagged ("und") subtitles stay ticked because they are usually English.
        /// </summary>
        public bool EnglishSubtitlesOnly
        {
            get => this.englishSubtitlesOnly;
            set
            {
                this.englishSubtitlesOnly = value;
                this.OnPropertyChanged(nameof(this.EnglishSubtitlesOnly));
                foreach (RemuxItem item in this.Items.Where(i => IsQueued(i.Status)))
                {
                    this.ApplyEnglishSubtitleFilter(item, value);
                }
            }
        }

        public static bool IsEnglishOrUnknown(string language)
        {
            if (string.IsNullOrWhiteSpace(language) || language.Equals("und", StringComparison.OrdinalIgnoreCase)) return true;
            return RemuxLanguages.ToIso639_2(language) == "eng";
        }

        private void ApplyEnglishSubtitleFilter(RemuxItem item, bool englishOnly)
        {
            foreach (RemuxTrack t in item.SubtitleTracks)
            {
                t.Include = !englishOnly || IsEnglishOrUnknown(t.Language);
            }
        }

        public string AudioLanguages { get => this.audioLanguages; set { this.audioLanguages = value; this.OnPropertyChanged(nameof(this.AudioLanguages)); } }

        public string SubtitleRule
        {
            get => this.subtitleRule;
            set
            {
                this.subtitleRule = value;
                this.OnPropertyChanged(nameof(this.SubtitleRule));
                this.OnPropertyChanged(nameof(this.IsSubtitleLanguageRule));
            }
        }

        public bool IsSubtitleLanguageRule => this.SubtitleRule == SubtitleRuleLanguages;

        public string SubtitleLanguages { get => this.subtitleLanguages; set { this.subtitleLanguages = value; this.OnPropertyChanged(nameof(this.SubtitleLanguages)); } }

        public bool IsRunning
        {
            get => this.isRunning;
            set
            {
                this.isRunning = value;
                this.OnPropertyChanged(nameof(this.IsRunning));
                this.OnPropertyChanged(nameof(this.IsNotRunning));
                CommandManager.InvalidateRequerySuggested();
            }
        }

        public bool IsNotRunning => !this.IsRunning;

        public string StatusText { get => this.statusText; set { this.statusText = value; this.OnPropertyChanged(nameof(this.StatusText)); } }

        public static string FfmpegPath => FindTool("ffmpeg.exe");

        public static string FfprobePath => FindTool("ffprobe.exe");

        /// <summary>Adds files or folders (folders are searched for video files).</summary>
        public async Task AddPathsAsync(IEnumerable<string> paths)
        {
            List<string> files = new List<string>();
            foreach (string p in paths)
            {
                if (Directory.Exists(p))
                {
                    files.AddRange(Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories).Where(IsVideoFile).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
                }
                else if (File.Exists(p) && IsVideoFile(p))
                {
                    files.Add(p);
                }
            }

            if (FfprobePath == null)
            {
                ShowMessage("ffprobe.exe was not found in the ReBrake 'ffmpeg' folder.", "ReBrake", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            int added = 0;
            List<string> failures = new List<string>();
            foreach (string file in files.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (this.Items.Any(i => string.Equals(i.SourcePath, file, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                this.StatusText = $"Reading {Path.GetFileName(file)}…";
                try
                {
                    RemuxItem item = await RemuxProbe.ProbeSourceAsync(FfprobePath, file);
                    this.WireDefaultExclusivity(item);
                    if (this.AutoAddSidecarSubtitles)
                    {
                        await this.AddSidecarSubtitlesAsync(item);
                    }

                    if (this.EnglishSubtitlesOnly)
                    {
                        this.ApplyEnglishSubtitleFilter(item, true);
                    }

                    this.Items.Add(item);
                    added++;
                    if (this.SelectedItem == null)
                    {
                        this.SelectedItem = item;
                    }
                }
                catch (Exception ex)
                {
                    RemuxLog.Write($"add failed: {file}: {ex}");
                    failures.Add($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            this.StatusText = $"{this.Items.Count} file(s) in the queue." + (added == 0 && files.Count == 0 ? " No video files were found." : string.Empty);
            if (failures.Count > 0)
            {
                ShowMessage("Some files couldn't be read:\n\n" + string.Join("\n", failures.Take(15)), "ReBrake", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            CommandManager.InvalidateRequerySuggested();
        }

        public async Task AddSubtitlePathsAsync(RemuxItem item, IEnumerable<string> paths)
        {
            List<string> failures = new List<string>();
            foreach (string path in paths)
            {
                if (item.SubtitleTracks.Any(t => t.IsExternal && string.Equals(t.ExternalPath, path, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                try
                {
                    RemuxTrack t = await RemuxProbe.ProbeSubtitleFileAsync(FfprobePath, path);
                    t.Include = !this.EnglishSubtitlesOnly || IsEnglishOrUnknown(t.Language);
                    t.PropertyChanged += (s, e) => this.OnTrackChanged(item.SubtitleTracks, s as RemuxTrack, e);
                    item.SubtitleTracks.Add(t);
                }
                catch (Exception ex)
                {
                    failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
                }
            }

            item.RefreshSummary();
            if (failures.Count > 0)
            {
                ShowMessage("Some subtitle files couldn't be read:\n\n" + string.Join("\n", failures), "ReBrake", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>Message box owned by the active ReBrake window, so it can't open hidden behind it.</summary>
        private static MessageBoxResult ShowMessage(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon)
        {
            Window owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                           ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
            return owner != null ? MessageBox.Show(owner, text, caption, buttons, icon) : MessageBox.Show(text, caption, buttons, icon);
        }

        public static bool IsVideoFile(string path) => VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        public static bool IsSubtitleFile(string path) => RemuxCodecs.SubtitleFileExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        private static bool IsQueued(RemuxStatus s) => s == RemuxStatus.Ready || s == RemuxStatus.Waiting || s == RemuxStatus.Failed || s == RemuxStatus.Cancelled;

        private static string FindTool(string exe)
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "ffmpeg", exe),
                Path.Combine(AppContext.BaseDirectory, exe),
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }

            string pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in pathVar.Split(Path.PathSeparator))
            {
                try
                {
                    string c = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(c)) return c;
                }
                catch (ArgumentException)
                {
                }
            }

            return null;
        }

        private async Task AddSidecarSubtitlesAsync(RemuxItem item)
        {
            string dir = Path.GetDirectoryName(item.SourcePath);
            string stem = Path.GetFileNameWithoutExtension(item.SourcePath);
            if (dir == null) return;

            List<string> matches = Directory.EnumerateFiles(dir, stem + ".*")
                .Where(f => IsSubtitleFile(f))
                .Where(f =>
                {
                    // "Movie.srt", "Movie.en.srt", "Movie.en.forced.srt" but not "Movie 2.srt"
                    string name = Path.GetFileName(f);
                    return name.Length > stem.Length && name[stem.Length] == '.';
                })
                .Where(f => !(f.EndsWith(".sub", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(f, ".idx"))))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (string f in matches)
            {
                try
                {
                    RemuxTrack t = await RemuxProbe.ProbeSubtitleFileAsync(FfprobePath, f);
                    item.SubtitleTracks.Add(t);
                    t.PropertyChanged += (s, e) => this.OnTrackChanged(item.SubtitleTracks, s as RemuxTrack, e);
                }
                catch
                {
                    // skip unreadable sidecar files silently
                }
            }
        }

        private void WireDefaultExclusivity(RemuxItem item)
        {
            foreach (RemuxTrack t in item.AudioTracks) t.PropertyChanged += (s, e) => this.OnTrackChanged(item.AudioTracks, s as RemuxTrack, e);
            foreach (RemuxTrack t in item.SubtitleTracks) t.PropertyChanged += (s, e) => this.OnTrackChanged(item.SubtitleTracks, s as RemuxTrack, e);
        }

        private void OnTrackChanged(IList<RemuxTrack> list, RemuxTrack changed, PropertyChangedEventArgs e)
        {
            if (changed == null) return;

            // Only one default track per type.
            if (e.PropertyName == nameof(RemuxTrack.IsDefault) && changed.IsDefault)
            {
                foreach (RemuxTrack other in list.Where(t => t != changed && t.IsDefault))
                {
                    other.IsDefault = false;
                }

                changed.Include = true;
            }
            else if (e.PropertyName == nameof(RemuxTrack.Include) && !changed.Include && changed.IsDefault)
            {
                changed.IsDefault = false;
            }
        }

        private async void AddFiles()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "Add videos to remux",
                Multiselect = true,
                Filter = "Video files|" + string.Join(";", VideoExtensions.Select(e => "*" + e)) + "|All files|*.*",
            };
            if (dlg.ShowDialog() == true)
            {
                await this.AddPathsAsync(dlg.FileNames);
            }
        }

        private async void AddFolder()
        {
            OpenFolderDialog dlg = new OpenFolderDialog { Title = "Add every video in a folder (including subfolders)", Multiselect = true };
            if (dlg.ShowDialog() == true)
            {
                await this.AddPathsAsync(dlg.FolderNames);
            }
        }

        private async void AddSubtitleFiles()
        {
            RemuxItem item = this.SelectedItem;
            if (item == null) return;

            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = $"Add subtitles to {item.FileName}",
                Multiselect = true,
                InitialDirectory = Path.GetDirectoryName(item.SourcePath),
                Filter = "Subtitle files|" + string.Join(";", RemuxCodecs.SubtitleFileExtensions.Select(e => "*" + e)) + "|All files|*.*",
            };
            if (dlg.ShowDialog() == true)
            {
                await this.AddSubtitlePathsAsync(item, dlg.FileNames);
            }
        }

        private void RemoveSubtitle(RemuxTrack track)
        {
            track ??= this.SelectedSubtitle;
            if (track == null || this.SelectedItem == null) return;

            if (track.IsExternal)
            {
                this.SelectedItem.SubtitleTracks.Remove(track);
                this.SelectedItem.RefreshSummary();
            }
            else
            {
                track.Include = false;
            }
        }

        private void SetAllSubtitles(bool include)
        {
            if (this.SelectedItem == null) return;
            foreach (RemuxTrack t in this.SelectedItem.SubtitleTracks) t.Include = include;
        }

        private void RemoveItem(RemuxItem item)
        {
            if (item == null) return;
            int index = this.Items.IndexOf(item);
            this.Items.Remove(item);
            this.SelectedItem = this.Items.Count == 0 ? null : this.Items[Math.Min(index, this.Items.Count - 1)];
            this.StatusText = $"{this.Items.Count} file(s) in the queue.";
        }

        private void ClearFinished()
        {
            foreach (RemuxItem i in this.Items.Where(i => i.Status == RemuxStatus.Done || i.Status == RemuxStatus.DoneWithWarnings).ToList())
            {
                this.Items.Remove(i);
            }

            if (!this.Items.Contains(this.SelectedItem)) this.SelectedItem = this.Items.FirstOrDefault();
        }

        /// <summary>Applies the language rules to every file in the queue.</summary>
        private void ApplyRules()
        {
            HashSet<string> audio = ParseLanguages(this.AudioLanguages);
            HashSet<string> subs = ParseLanguages(this.SubtitleLanguages);

            foreach (RemuxItem item in this.Items)
            {
                if (audio.Count > 0)
                {
                    bool any = false;
                    foreach (RemuxTrack t in item.AudioTracks)
                    {
                        t.Include = audio.Contains(t.Language ?? "und");
                        any |= t.Include;
                    }

                    // Never leave a file silent by accident: keep the first track if nothing matched.
                    if (!any && item.AudioTracks.Count > 0)
                    {
                        item.AudioTracks[0].Include = true;
                    }

                    if (!item.AudioTracks.Any(t => t.IsDefault))
                    {
                        RemuxTrack first = item.AudioTracks.FirstOrDefault(t => t.Include);
                        if (first != null) first.IsDefault = true;
                    }
                }

                foreach (RemuxTrack t in item.SubtitleTracks)
                {
                    if (this.SubtitleRule == SubtitleRuleNone) t.Include = false;
                    else if (this.SubtitleRule == SubtitleRuleAll) t.Include = true;
                    else t.Include = subs.Contains(t.Language ?? "und");
                }
            }

            this.StatusText = "Track rules applied to all files. You can still change tracks file by file.";
        }

        private static HashSet<string> ParseLanguages(string text)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in (text ?? string.Empty).Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                set.Add(RemuxLanguages.ToIso639_2(part) ?? part.Trim());
            }

            return set;
        }

        private void BrowseOutput()
        {
            OpenFolderDialog dlg = new OpenFolderDialog { Title = "Where should remuxed files go?" };
            if (dlg.ShowDialog() == true)
            {
                this.OutputFolder = dlg.FolderName;
            }
        }

        private void OpenOutput(RemuxItem item)
        {
            try
            {
                if (item?.OutputPath != null && File.Exists(item.OutputPath))
                {
                    Process.Start("explorer.exe", $"/select,\"{item.OutputPath}\"");
                }
                else
                {
                    string folder = !string.IsNullOrWhiteSpace(this.OutputFolder) ? this.OutputFolder : Path.GetDirectoryName(item?.SourcePath ?? string.Empty);
                    if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    {
                        Process.Start("explorer.exe", $"\"{folder}\"");
                    }
                }
            }
            catch (Exception)
            {
                // Explorer unavailable; nothing to do.
            }
        }

        private async Task StartAsync()
        {
            string ffmpeg = FfmpegPath;
            if (ffmpeg == null)
            {
                ShowMessage("ffmpeg.exe was not found in the ReBrake 'ffmpeg' folder.", "ReBrake", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!string.IsNullOrWhiteSpace(this.OutputFolder) && !Directory.Exists(this.OutputFolder))
            {
                try
                {
                    Directory.CreateDirectory(this.OutputFolder);
                }
                catch (Exception ex)
                {
                    ShowMessage($"Couldn't create the output folder:\n{ex.Message}", "ReBrake", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            RemuxOptions options = new RemuxOptions
            {
                Container = this.Container,
                OutputFolder = string.IsNullOrWhiteSpace(this.OutputFolder) ? null : this.OutputFolder.Trim(),
                Overwrite = this.Overwrite,
                KeepChapters = this.KeepChapters,
                KeepAttachments = this.KeepAttachments,
                FastStart = this.FastStart,
            };

            List<RemuxItem> jobs = this.Items.Where(i => IsQueued(i.Status)).ToList();
            foreach (RemuxItem j in jobs)
            {
                j.Status = RemuxStatus.Waiting;
                j.Progress = 0;
                j.Message = null;
            }

            this.cancellation = new CancellationTokenSource();
            this.OverallProgress = 0;
            this.IsRunning = true;
            int done = 0, failed = 0;

            try
            {
                for (int n = 0; n < jobs.Count; n++)
                {
                    RemuxItem item = jobs[n];
                    if (this.cancellation.IsCancellationRequested)
                    {
                        item.Status = RemuxStatus.Cancelled;
                        continue;
                    }

                    this.StatusText = $"Remuxing {n + 1} of {jobs.Count}: {item.FileName}";
                    this.SelectedItem = item;
                    item.Status = RemuxStatus.Running;

                    RemuxPlan plan = RemuxCommandBuilder.Build(item, options);
                    item.OutputPath = plan.OutputPath;
                    if (!plan.HasOutputStreams)
                    {
                        item.Status = RemuxStatus.Failed;
                        item.Message = "No tracks are selected.";
                        failed++;
                        continue;
                    }

                    if (!item.AudioTracks.Any(t => t.Include) && item.AudioTracks.Count > 0)
                    {
                        plan.Warnings.Add("No audio tracks were selected; the output has no sound.");
                    }

                    RemuxResult result;
                    try
                    {
                        int index = n;
                        result = await RemuxRunner.RunAsync(ffmpeg, plan, item.Duration, new Progress<double>(p =>
                        {
                            item.Progress = p * 100;
                            this.OverallProgress = (index + p) / jobs.Count * 100;
                        }), this.cancellation.Token);
                    }
                    catch (Exception ex)
                    {
                        result = new RemuxResult { Success = false, Log = ex.Message };
                    }

                    if (result.Cancelled)
                    {
                        item.Status = RemuxStatus.Cancelled;
                        item.Progress = 0;
                        item.Message = "Stopped.";
                    }
                    else if (result.Success)
                    {
                        item.Status = plan.Warnings.Count > 0 ? RemuxStatus.DoneWithWarnings : RemuxStatus.Done;
                        item.Message = plan.Warnings.Count > 0 ? string.Join("\n", plan.Warnings) : "Saved as " + Path.GetFileName(plan.OutputPath);
                        done++;
                    }
                    else
                    {
                        item.Status = RemuxStatus.Failed;
                        item.Progress = 0;
                        item.Message = ExplainFailure(result.Log, options.Container);
                        failed++;
                    }

                    this.LogToActivityWindow(item, result);
                }
            }
            finally
            {
                this.IsRunning = false;
                this.cancellation.Dispose();
                this.cancellation = null;
            }

            this.StatusText = $"Finished: {done} remuxed" + (failed > 0 ? $", {failed} failed (select a file to see why)." : ".");
        }

        private static string ExplainFailure(string log, RemuxContainer c)
        {
            string[] lines = (log ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Skip(1).ToArray();
            string text = string.Join("\n", lines.TakeLast(6));

            string hint = null;
            if (text.Contains("codec not currently supported in container", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Could not find tag for codec", StringComparison.OrdinalIgnoreCase))
            {
                hint = c == RemuxContainer.MKV
                    ? "One of the tracks can't be stored in MKV. Try leaving it out."
                    : $"One of the tracks can't be stored in {c}. Try MKV, or leave that track out.";
            }
            else if (text.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
            {
                hint = "Windows refused to write the file. Is it open in another program, or is the folder read-only?";
            }
            else if (text.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                hint = "The output file already exists. Tick 'Overwrite existing files' or choose another folder.";
            }

            return (hint != null ? hint + "\n\n" : string.Empty) + (text.Length > 0 ? "FFmpeg said:\n" + text : "FFmpeg failed without a message.");
        }

        private void LogToActivityWindow(RemuxItem item, RemuxResult result)
        {
            try
            {
                Debug.WriteLine($"[Remux] {item.SourcePath} -> {item.OutputPath}: {item.Status}\n{result.Log}");
            }
            catch
            {
            }
        }

        /// <summary>Minimal ICommand with a parameter.</summary>
        public class DelegateCommand : ICommand
        {
            private readonly Action<object> execute;
            private readonly Func<object, bool> canExecute;

            public DelegateCommand(Action<object> execute, Func<object, bool> canExecute = null)
            {
                this.execute = execute;
                this.canExecute = canExecute;
            }

            public event EventHandler CanExecuteChanged
            {
                add => CommandManager.RequerySuggested += value;
                remove => CommandManager.RequerySuggested -= value;
            }

            public bool CanExecute(object parameter) => this.canExecute?.Invoke(parameter) ?? true;

            public void Execute(object parameter) => this.execute(parameter);
        }
    }
}
