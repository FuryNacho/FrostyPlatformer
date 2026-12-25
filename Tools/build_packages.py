"""
build_packages.py — Bygger spelets paket för Windows, Linux och Raspberry Pi som zip-filer med kontrollsummor.

Körs med: python Tools/build_packages.py <utmapp>        t.ex. artifacts/paket-1.0
Kräver: Python-standardbiblioteket, dotnet och git. Första gången hämtar dotnet delar av .NET från nuget.org.

Utmappen måste vara ny eller tom, inget skrivs över.
SHA256SUMS.txt skrivs sist. Saknas den blev paketen inte klara.
"""

import argparse
import hashlib
import os
import subprocess
import sys
import tempfile
import zipfile

ROOT    = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PROJECT = os.path.join(ROOT, "FrostyPlatformer", "FrostyPlatformer.csproj")
GAME    = "PenguinAfterAllRemastered"
SOUND   = "Resources/Assets/Sound/"
SUMS    = "SHA256SUMS.txt"

# Det som ska ligga bredvid Resources. MonoGame har ingen SDL för arm64, där används systemets egen.
PROGRAM_FILES = {
    "win-x64":     {GAME + ".exe", "SDL2.dll", "openal.dll"},
    "linux-x64":   {GAME, "libSDL2-2.0.so.0", "libopenal.so"},
    "linux-arm64": {GAME, "libopenal.so"},
}
WAV_PACKAGE = "linux-arm64"     # csproj väljer musikformat, här kontrolleras bara att det blev rätt


def run_dotnet(*arguments):
    """Kör dotnet från projektets rot. En varning räknas som ett fel."""
    done = subprocess.run(["dotnet", *arguments, "-warnaserror"], cwd=ROOT, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, encoding="utf-8", errors="replace")
    if done.returncode != 0:
        raise ValueError(f"dotnet {arguments[0]} misslyckades eller gav varningar:\n{done.stdout}")


def files_in_git(folder):
    """Alla filer git känner till under mappen, med sökvägar räknade från den."""
    listed = subprocess.run(["git", "ls-files", "-z"], cwd=os.path.join(ROOT, folder), check=True, capture_output=True)
    return set(filter(None, listed.stdout.decode("utf-8").split("\0")))


def expected_files(rid):
    """Precis de filer som ska finnas i paketet."""
    resources = {"Resources/" + name for name in files_in_git("FrostyPlatformer/Resources")}
    if rid == WAV_PACKAGE:
        resources = {name for name in resources if not (name.startswith(SOUND) and name.endswith(".ogg"))}
        resources |= {SOUND + name for name in files_in_git("MusicOriginals")}
    return PROGRAM_FILES[rid] | resources


def check_package(folder, rid):
    """
    Listar filerna i mappen, utan pdb. Är det inte precis de väntade blir det fel.
    En sparfil, en logg, en egen bana eller en låt i fel format finns aldrig bland de väntade,
    så de behöver ingen egen lista som kan bli gammal.
    """
    found = {os.path.relpath(os.path.join(parent, name), folder).replace(os.sep, "/")
             for parent, _, names in os.walk(folder) for name in names if not name.endswith(".pdb")}
    expected = expected_files(rid)
    problems = [f"  ska inte vara med: {name}" for name in sorted(found - expected)]
    problems += [f"  saknas: {name}" for name in sorted(expected - found)]
    if problems:
        raise ValueError(f"Fel filer i paketet för {rid}:\n" + "\n".join(problems))
    return sorted(found)


def write_zip(path, top, folder, names):
    """Packar filerna under mappen top. Spelfilen för Linux går att starta direkt efter uppackning."""
    with zipfile.ZipFile(path, "x", zipfile.ZIP_DEFLATED) as package:
        for name in names:
            source = os.path.join(folder, name)
            entry  = zipfile.ZipInfo.from_file(source, f"{top}/{name}")
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.create_system = 3         # Unix, annars läses inte rättigheterna
            entry.external_attr = (0o100755 if name == GAME else 0o100644) << 16
            with open(source, "rb") as f:
                package.writestr(entry, f.read())


def build_package(rid, out):
    """Bygger, kontrollerar och packar ett paket. Svarar med zip-filens namn."""
    top = f"PenguinAfterAll-{rid}"
    with tempfile.TemporaryDirectory(prefix="paket-") as folder:
        run_dotnet("publish", PROJECT, "-c", "Release", "-r", rid, "--self-contained",
                   "-p:PublishSingleFile=true", "-o", folder)
        write_zip(os.path.join(out, top + ".zip"), top, folder, check_package(folder, rid))
    return top + ".zip"


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description="Bygger spelets paket som zip-filer med kontrollsummor.")
    parser.add_argument("utmapp", help="ny eller tom mapp för zip-filerna")
    out = os.path.abspath(parser.parse_args().utmapp)
    try:
        os.makedirs(out, exist_ok=True)
        if os.listdir(out):
            raise ValueError(f"Utmappen är inte tom: {out}")

        # Publish kompilerar bara det som ändrats, och tiger då om gamla varningar. Därför byggs allt om först.
        print("Bygger om och letar varningar ...", flush=True)
        run_dotnet("build", PROJECT, "-c", "Release", "--no-incremental")

        packages = []
        for rid in PROGRAM_FILES:
            print(f"Bygger paketet för {rid} ...", flush=True)
            packages.append(build_package(rid, out))

        sums = {name: sha256(os.path.join(out, name)) for name in packages}
        with open(os.path.join(out, SUMS), "w", encoding="ascii", newline="\n") as f:
            f.writelines(f"{value}  {name}\n" for name, value in sums.items())
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(f"AVBRUTET, inga färdiga paket. {error}")

    print(f"Klart: {out}")
    for name, value in sums.items():
        print(f"{value}  {name}  {os.path.getsize(os.path.join(out, name)) / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
