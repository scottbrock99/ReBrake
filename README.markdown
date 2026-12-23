<img src="graphics/rebrake/rebrake-icon.png" alt="ReBrake icon" width="96" align="right" />

# ReBrake

**ReBrake** is a free video converter and remuxer for Windows. It's an unofficial build of [HandBrake](https://handbrake.fr) that adds a lossless **Remux** mode, so you can convert MKV to MP4 without re-encoding, or re-encode as you would in HandBrake.

> ReBrake is not made, endorsed or supported by the HandBrake Team. Please don't ask them for help with it. Everything that comes from HandBrake belongs to its authors, and you can get the original at [handbrake.fr](https://handbrake.fr).

## Download

Get the installer from the [**Releases**](../../releases) page (Windows 10/11, 64-bit). No separate .NET install is needed.

The installer isn't code-signed, so Windows may show **"Windows protected your PC"**. Click **More info → Run anyway**.

ReBrake installs separately from HandBrake and keeps its own settings in `%AppData%\ReBrake`, so both can be installed side by side.

## How to convert MKV to MP4 without re-encoding

1. Press **Ctrl+R**, or click the Remux button on the toolbar.
2. Add your files or a whole folder, or drag them in.
3. Choose MP4 as the container, and untick any audio or subtitle tracks you don't want.
4. Start the queue. The video is copied as it is, so there's no quality loss.

![ReBrake's Remux window with three MKV files in the queue and the audio and subtitle tracks to keep](graphics/rebrake/remux-window.png)

## ReBrake or HandBrake?

| | HandBrake | ReBrake |
|---|---|---|
| Re-encode video (H.264, HEVC, AV1 and more) | Yes | Yes |
| Change the container without re-encoding (remux) | No | Yes |
| Made and supported by the HandBrake Team | Yes | No |
| Platforms | Windows, macOS, Linux | Windows |

If you only need to re-encode, use the original [HandBrake](https://handbrake.fr).

## What's added

Everything in HandBrake works as before. The HandBrake version each ReBrake release is based on is in its release title and in `win/CS/ReBrake/versions.json`. On top of that, ReBrake adds:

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

## Automatic updates

A GitHub Actions workflow ([`.github/workflows/rebrake.yml`](.github/workflows/rebrake.yml)) runs every Monday:

1. It checks for a new [HandBrake release](https://github.com/HandBrake/HandBrake/releases) and a new [FFmpeg build](https://github.com/GyanD/codexffmpeg/releases).
2. If either is newer than what's in `win/CS/ReBrake/versions.json`, it re-applies ReBrake's changes to the new HandBrake version and bumps the ReBrake version.
3. It puts the update on its own branch and builds a test installer on Windows, in a draft release that isn't public.

Nothing is published automatically. After the test installer has been checked, the branch is merged and the workflow is run by hand with *Release the current version* ticked. If ReBrake's changes don't apply cleanly to a new HandBrake, the run fails and nothing is built. You can also run it by hand from the **Actions** tab, and tick *Release the current version* to rebuild the current version.

## Building

ReBrake changes only the Windows GUI (`win/CS`). Its renames (exe name, icon, window titles) are applied at build time by `win/CS/ReBrake/apply_branding.py`, so HandBrake's own project and translation files stay untouched and new HandBrake versions merge cleanly.

```
python win/CS/ReBrake/apply_branding.py
dotnet publish win/CS/HandBrakeWPF/HandBrakeWPF.csproj -c Release -r win-x64 --self-contained true
dotnet publish win/CS/HandBrake.Worker/HandBrake.Worker.csproj -c Release -r win-x64 --self-contained true
```

Then put the official HandBrake engine (`hb.dll`, from the matching HandBrake Windows release) next to `ReBrake.exe`, and `ffmpeg.exe` and `ffprobe.exe` in an `ffmpeg` subfolder. The installer script is `win/CS/ReBrake/installer/ReBrake.nsi` (NSIS 3).

## License

ReBrake is licensed under the [GNU General Public License, version 2](LICENSE), like HandBrake. This repository is the complete source for ReBrake's changes. The FFmpeg build it bundles is also GPL; its source is available from [FFmpeg](https://ffmpeg.org/download.html) and [gyan.dev](https://www.gyan.dev/ffmpeg/builds/).

HandBrake is © the HandBrake Team. See [AUTHORS.markdown](AUTHORS.markdown).
