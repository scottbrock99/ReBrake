<img src="graphics/rebrake/rebrake-icon.png" alt="ReBrake icon" width="96" align="right" />

# ReBrake

**ReBrake** is an unofficial Windows build of [HandBrake](https://handbrake.fr) 1.9.2 that adds a lossless **Remux** mode. It can re-encode, like HandBrake, or remux.

> ReBrake is not made, endorsed or supported by the HandBrake Team. Please don't ask them for help with it. Everything that comes from HandBrake belongs to its authors, and you can get the original at [handbrake.fr](https://handbrake.fr).

## Download

Get the installer from the [**Releases**](../../releases) page (Windows 10/11, 64-bit). No separate .NET install is needed.

The installer isn't code-signed, so Windows may show **"Windows protected your PC"**. Click **More info → Run anyway**.

ReBrake installs separately from HandBrake and keeps its own settings in `%AppData%\ReBrake`, so both can be installed side by side.

## What's added

Everything in HandBrake 1.9.2 works as before. On top of that, ReBrake adds:

- **Remux window** (toolbar button, Tools menu, or **Ctrl+R**). It copies streams into a new container without re-encoding, so there's no quality loss and it runs about as fast as a file copy.
  - **Containers:** MKV, MP4, M4V, MOV and TS.
  - **Track picking:** keep or drop each video, audio and subtitle track, and set language, title, Default and Forced flags.
  - **Select all / Deselect all** for audio and subtitle tracks.
  - **English subtitles only:** on by default. Subtitles tagged in other languages start unticked.
  - **Add subtitles from a file:** .srt, .ass/.ssa, .vtt, .sup, .idx/.sub. A name like `Movie.en.forced.srt` sets the language and Forced flag, and Windows-1252 SRT files are read correctly.
  - **Batch queue:** add files or whole folders, or drag them in. Batch rules can keep only certain audio and subtitle languages for every file.
  - **Safe output:** the source file is never overwritten, and HEVC is tagged `hvc1` in MP4 for Apple and TV playback. A clear note explains anything a container can't hold, such as image subtitles in MP4.
- **Theme switch:** Tools → Theme → Light / Dark / Match Windows.
- **Its own name, icon and settings folder.** HandBrake's updater is turned off, because it would replace ReBrake with stock HandBrake.
- **ReBrake update notices:** once a day, ReBrake checks this repository's [Releases](../../releases) and tells you when a newer version is out. You can also use **Help → Check for Updates**. The About box shows the ReBrake version and the HandBrake version it's based on.

## How Remux works

Remux uses a bundled [FFmpeg](https://ffmpeg.org) (`ffmpeg.exe`/`ffprobe.exe`) to stream-copy the selected tracks. The code is in:

- `win/CS/HandBrakeWPF/Services/Remux/` (probing, building the FFmpeg command, running it with progress)
- `win/CS/HandBrakeWPF/ViewModels/RemuxViewModel.cs` and `win/CS/HandBrakeWPF/Views/RemuxView.xaml` (the window)

## Versioning

ReBrake uses its own [semantic version](https://semver.org) (`v1.0.0`, `v1.1.0`, …), independent of HandBrake's. Each release title says which HandBrake it's based on. The version lives in `win/CS/HandBrakeWPF/Services/ReBrake/ReBrakeInfo.cs`.

- **Patch** (v1.0.**1**): fixes, FFmpeg updates, HandBrake bug-fix releases.
- **Minor** (v1.**1**.0): new ReBrake features, or a new HandBrake feature release.
- **Major** (v**2**.0.0): changes that break existing use, or HandBrake 2.0.

## Building

ReBrake changes only the Windows GUI (`win/CS`). The installer bundles:

- the official HandBrake 1.9.2 engine (`hb.dll`) from the HandBrake release, and
- a 64-bit GPL FFmpeg build from [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds).

To build the GUI with the .NET 8 SDK:

```
dotnet publish win/CS/HandBrakeWPF/HandBrakeWPF.csproj -c Release -r win-x64 --self-contained true
dotnet publish win/CS/HandBrake.Worker/HandBrake.Worker.csproj -c Release -r win-x64 --self-contained true
```

Put `hb.dll` next to `ReBrake.exe`, and `ffmpeg.exe` and `ffprobe.exe` in an `ffmpeg` subfolder.

## License

ReBrake is licensed under the [GNU General Public License, version 2](LICENSE), like HandBrake. This repository is the complete source for ReBrake's changes. The FFmpeg build it bundles is also GPL; its source is available from [FFmpeg](https://ffmpeg.org/download.html) and [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds).

HandBrake is © the HandBrake Team. See [AUTHORS.markdown](AUTHORS.markdown).
