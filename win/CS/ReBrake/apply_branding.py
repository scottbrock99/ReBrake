#!/usr/bin/env python3
"""
ReBrake build-time branding.

HandBrake rewrites its project file and translation files in nearly every release.
Keeping ReBrake's renames out of those files (and applying them here, just before
a build) lets new HandBrake versions merge without conflicts.

Run from anywhere:  python win/CS/ReBrake/apply_branding.py
It only edits the working tree and is safe to run more than once.
"""
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # win/CS
WPF = os.path.join(ROOT, "HandBrakeWPF")

# Short user-facing strings where "HandBrake" means this app (window titles, About, Quit...).
RESX_KEYS = {
    "HandBrake_Title", "Main_AlreadyEncoding", "Main_ScanNoTitlesFoundMessage", "Queue_AlreadyEncoding",
    "Options_About", "WhenDone_QuitHandBrake", "SourceSelection_AboutHandBrake", "Notifications_EncodeDone",
    "Notifications_QueueDone", "MainView_OpenHandBrake", "Startup_UnableToStart",
    "OptionsView_ResetSafeModeMessage", "TaskTrayStatusTitle",
}


def read(path):
    with open(path, "rb") as f:
        raw = f.read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    return raw.decode("utf-8-sig"), bom


def write(path, text, bom):
    with open(path, "wb") as f:
        f.write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))


def brand_resx():
    changed = 0
    for path in glob.glob(os.path.join(WPF, "Properties", "Resources*.resx")):
        text, bom = read(path)

        def fix(m):
            nonlocal changed
            name, middle, value, end = m.group(1), m.group(2), m.group(3), m.group(4)
            if name in RESX_KEYS and "HandBrake" in value:
                changed += 1
                value = value.replace("HandBrake", "ReBrake")
            return name + middle + value + end

        new_text = re.sub(r'(?s)(?<=<data name=")([^"]+)(".*?<value>)(.*?)(</value>)', fix, text)
        if new_text != text:
            write(path, new_text, bom)
    return changed


def set_prop(text, name, value):
    pattern = re.compile(r"<%s>.*?</%s>" % (name, name), re.S)
    if pattern.search(text):
        return pattern.sub("<%s>%s</%s>" % (name, value, name), text, count=1)
    return text.replace("<OutputType>", "<%s>%s</%s>\n    <OutputType>" % (name, value, name), 1)


def brand_csproj():
    path = os.path.join(WPF, "HandBrakeWPF.csproj")
    text, bom = read(path)
    original = text
    text = set_prop(text, "AssemblyName", "ReBrake")
    text = set_prop(text, "PackageId", "ReBrake")
    text = set_prop(text, "Product", "ReBrake")
    text = set_prop(text, "ApplicationIcon", "rebrake.ico")
    text = set_prop(text, "Description", "ReBrake: HandBrake with a lossless Remux mode. GPL-licensed.")
    for item in (r"rebrake.ico", r"Views\Images\Remux.png"):
        if 'Include="%s"' % item not in text:
            text = text.replace('<Resource Include="handbrakepineapple.ico" />',
                                '<Resource Include="handbrakepineapple.ico" />\n    <Resource Include="%s" />' % item, 1)
    if text != original:
        write(path, text, bom)
    return text != original


def main():
    n = brand_resx()
    c = brand_csproj()
    print("ReBrake branding: %d translated strings updated, project file %s." % (n, "updated" if c else "already branded"))
    if 'Include="rebrake.ico"' not in read(os.path.join(WPF, "HandBrakeWPF.csproj"))[0]:
        print("ERROR: could not add ReBrake resources to HandBrakeWPF.csproj", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
