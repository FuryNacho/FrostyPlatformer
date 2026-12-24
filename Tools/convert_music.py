"""
convert_music.py — Gör om musiken i MusicOriginals från wav till ogg i spelets Sound-mapp.

Körs med: python Tools/convert_music.py [--ffmpeg <sökväg>]
Kräver: inget utöver Python-standardbiblioteket och den ffmpeg som följer med MonoGames
paket dotnet-mgcb i NuGet-mappen. Inget laddas ned.

Originalen ändras aldrig. Samma original ger alltid samma bytes, så en ny körning syns
inte i git om inget har ändrats.
Varje ogg avkodas igen och måste ha exakt lika många ramar som originalet. En enda ram
för mycket eller för lite hörs när låten börjar om. Stämmer det inte skrivs filen inte.
"""

import argparse
import glob
import os
import shutil
import struct
import subprocess
import sys
import tempfile

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
ORIGINALS  = os.path.join(SCRIPT_DIR, "..", "MusicOriginals")
SOUND      = os.path.join(SCRIPT_DIR, "..", "FrostyPlatformer", "Resources", "Assets", "Sound")
NUGET      = os.environ.get("NUGET_PACKAGES") or os.path.join(os.path.expanduser("~"), ".nuget", "packages")

QUALITY   = "6"                             # libvorbis skala -1 till 10
BIT_EXACT = ["-fflags", "+bitexact", "-flags:a", "+bitexact"]   # inga slumptal eller versionsnamn i filen
PLATFORMS = {"win32": "windows-x64/ffmpeg.exe", "linux": "linux-x64/ffmpeg", "darwin": "osx/ffmpeg"}


def find_ffmpeg():
    """Den ffmpeg som följer med MonoGame, oavsett vilken version av paketet som är hämtad."""
    pattern = os.path.join(NUGET, "dotnet-mgcb", "*", "tools", "*", "any", PLATFORMS.get(sys.platform, "-"))
    found = sorted(glob.glob(pattern))
    if not found:
        raise OSError(f"Hittar ingen ffmpeg: {pattern}. Ange den med --ffmpeg <sökväg>.")
    return found[-1]


def count_frames(path):
    """Ramar, kanaler och frekvens i en wav-fil. En ram är ett prov från varje kanal."""
    with open(path, "rb") as f:
        raw = f.read()
    if raw[:4] != b"RIFF" or raw[8:12] != b"WAVE":
        raise ValueError("är ingen wav-fil")
    parts, pos = {}, 12
    while pos + 8 <= len(raw):
        name, size = struct.unpack_from("<4sI", raw, pos)
        parts[name] = (pos + 8, size)
        pos += 8 + size + size % 2          # delar med udda längd fylls ut med en byte
    fmt, _ = parts[b"fmt "]
    start, size = parts[b"data"]
    if start + size > len(raw):
        raise ValueError("är avklippt")
    _, channels, rate, _, _, bits = struct.unpack_from("<HHIIHH", raw, fmt)
    # Räkna inte från filens egen blockstorlek: i uno.wav är den fel (2 i stället för 4).
    return size // (channels * bits // 8), channels, rate


def run(ffmpeg, *arguments):
    result = subprocess.run([ffmpeg, "-hide_banner", "-loglevel", "error", "-y", *arguments],
                            capture_output=True, text=True, errors="replace")
    if result.returncode != 0:
        raise ValueError("ffmpeg: " + result.stderr.strip())


def convert(ffmpeg, original, work_dir):
    name  = os.path.splitext(os.path.basename(original))[0]
    ogg   = os.path.join(work_dir, name + ".ogg")
    check = os.path.join(work_dir, name + ".wav")
    run(ffmpeg, "-i", original, "-map", "0:a", "-map_metadata", "-1",
        "-c:a", "libvorbis", "-q:a", QUALITY, *BIT_EXACT, ogg)
    run(ffmpeg, "-i", ogg, "-c:a", "pcm_s16le", check)

    before, after = count_frames(original), count_frames(check)
    if before != after:
        raise ValueError(f"(ramar, kanaler, frekvens) blev {after} men originalet har {before}")
    shutil.copyfile(ogg, os.path.join(SOUND, name + ".ogg"))
    return f"{before[0]} ramar, {os.path.getsize(original) / 1e6:.1f} MB -> {os.path.getsize(ogg) / 1e6:.1f} MB"


def main():
    parser = argparse.ArgumentParser(description="Gör om MusicOriginals/*.wav till ogg i spelets Sound-mapp.")
    parser.add_argument("--ffmpeg", help="sökväg till ffmpeg, om den inte ligger i NuGet-mappen")
    try:
        ffmpeg = parser.parse_args().ffmpeg or find_ffmpeg()
    except OSError as error:
        print(error)
        return 1

    originals = sorted(glob.glob(os.path.join(ORIGINALS, "*.wav")))
    if not originals:
        print("Inga wav-filer i " + os.path.normpath(ORIGINALS))
        return 1

    failed = False
    with tempfile.TemporaryDirectory() as work_dir:
        for original in originals:
            name = os.path.basename(original)
            try:
                print(f"  {name}: {convert(ffmpeg, original, work_dir)}")
            except (OSError, ValueError, KeyError, struct.error) as error:
                failed = True
                print(f"  {name}: INTE OMGJORD, {error}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
