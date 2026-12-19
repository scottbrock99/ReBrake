ReBrake {VERSION} (based on HandBrake {HANDBRAKE})
==================================================

ReBrake is HandBrake {HANDBRAKE} (https://handbrake.fr) with a lossless Remux mode added.
It is an unofficial build, not made or supported by the HandBrake Team.

Run ReBrake.exe. No installer and no .NET install are needed.

Everything HandBrake does is unchanged: open a source, pick a preset, encode.

THEME: Tools > Theme > Light, Dark or Match Windows (ReBrake offers to restart to apply it).

REMUX (no re-encoding)
----------------------
Click the "Remux" toolbar button (or Tools > Remux, or Ctrl+R).
If a video is open in the main window, it is added for you.

- Add Files / Add Folder, or drag videos or a folder onto the window: they form a batch queue.
- Pick a file in the queue to choose its tracks:
    Video / Audio / Subtitles: tick "Keep" to include or untick to exclude.
    Language, Title, Default and Forced can be changed per track.
- Add subtitles from a file: "Add Subtitle File..." or drag .srt .ass .ssa .vtt .sup .idx/.sub
  files onto the window (they go to the selected video).
  A file named like "Movie.en.forced.srt" sets the language (eng) and the Forced flag for you.
  Only subtitles inside the video are listed; outside subtitle files appear only when you add them.
  Windows-1252 (accented) SRT files are detected and read correctly.
- Output: MKV, MP4, M4V, MOV or TS. Saved next to the source unless you choose a folder.
  The source file is never overwritten, and existing files get " (1)" etc. unless
  "Overwrite existing files" is ticked.
- English subtitles only (on by default, under Output): subtitles tagged with another language
  start unticked. Subtitles with no language tag stay ticked. Tick any track by hand to keep it.
- Select all / Deselect all: the checkbox at the top of the Audio and Subtitles lists.
  From a mixed selection, one click unticks everything; the next click ticks everything.
- Batch track rules: keep only certain audio languages (e.g. "eng, jpn") and
  keep all, none, or only some subtitle languages for every file at once.

Container notes
- MKV keeps everything: any audio, PGS/VobSub image subtitles, styled ASS subtitles, fonts, chapters.
- MP4/M4V/MOV: text subtitles are converted to MP4 text (ASS styling is lost);
  image subtitles (PGS/VobSub) can't be stored and are left out with a note.
  HEVC video is tagged hvc1 so Apple devices and TVs play it.
- TS: text and Blu-ray subtitles and chapters can't be stored.

FILES
- ReBrake.exe ............ the app (built from HandBrake's Windows source)
- hb.dll ................. HandBrake {HANDBRAKE} encoding engine (official release build)
- ffmpeg\ ................ FFmpeg and ffprobe, used only by Remux (FFmpeg {FFMPEG}, GPL build from gyan.dev; see ffmpeg\LICENSE.txt)
- doc\COPYING ............ GNU GPL v2
- Source code ............ https://github.com/scottbrock99/ReBrake

An installer (ReBrake-v{VERSION}-Setup.exe) adds Start menu and optional desktop shortcuts
and an entry in Settings > Apps for uninstalling.

Settings and presets are kept in %AppData%\ReBrake, separate from any HandBrake install.
HandBrake's own updater is turned off (it would replace ReBrake with stock HandBrake).
Instead, ReBrake checks its GitHub releases once a day and tells you when a newer version is out.
You can also use Help > Check for Updates, or visit https://github.com/scottbrock99/ReBrake/releases
