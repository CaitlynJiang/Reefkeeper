"""Import recorded tutorial strokes from a USB headset or an exported SwimTakes folder."""
import argparse
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory, NamedTemporaryFile


PROJECT = Path(__file__).resolve().parents[1] / "Reefkeeper"
DESTINATION = PROJECT / "Assets/Reefkeeper/Resources/SwimLesson/Takes"
STROKES = ("SwimForward", "FullStop", "SwimBack", "SwimLeft", "SwimRight", "SwimUp", "SwimDown")


def find_adb():
    if adb := shutil.which("adb"):
        return adb
    version = (PROJECT / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    sdk_paths = [Path(os.environ[key]) for key in ("ANDROID_SDK_ROOT", "ANDROID_HOME") if os.environ.get(key)]
    sdk_paths += [Path(os.environ.get("LOCALAPPDATA", "")) / "Android/Sdk"]
    for editors in (Path("C:/Applications/Unity"), Path("C:/Program Files/Unity/Hub/Editor")):
        sdk_paths.append(editors / version / "Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
    for sdk in sdk_paths:
        adb = sdk / "platform-tools/adb.exe"
        if adb.is_file():
            return str(adb)
    raise ValueError("ADB not found. Add Android SDK platform-tools to PATH, or use --from-folder.")


def pull(folder, serial):
    adb = [find_adb()]
    if serial:
        adb += ["-s", serial]
    settings = (PROJECT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
    package = re.search(r"(?m)^  applicationIdentifier:\s*\n    Android: ([\w.]+)", settings).group(1)
    remote = f"/sdcard/Android/data/{package}/files/SwimTakes"
    result = subprocess.run([*adb, "pull", remote, str(folder)], capture_output=True, text=True, timeout=60)
    if result.returncode:
        raise ValueError((result.stderr or result.stdout).strip() +
                         "\nCheck USB debugging authorization. In Record Tutorial, confirm the take with Next or Finish.")


def validate(data):
    take = json.loads(data)
    frames = take["frames"]
    if take["version"] != 1 or not 16 <= len(frames) <= 180:
        raise ValueError("Unsupported version or frame count")
    previous = None
    for frame in frames:
        time = frame["time"]
        if not 0 <= time <= 2.01 or (previous is not None and not 0 < time - previous <= .160001):
            raise ValueError("Invalid timestamps or tracking gap")
        previous = time
        for side in ("left", "right"):
            joints = frame[side]
            if len(joints) != 17:
                raise ValueError(f"Incomplete {side} hand")
            points = [tuple(joint[axis] for axis in "xyz") for joint in joints]
            if not all(math.hypot(*point) < 3 for point in points):
                raise ValueError(f"Invalid {side} hand coordinates")
            x, y, z = (a - b for a, b in zip(points[1], points[13]))
            u, v, w = (a - b for a, b in zip(points[5], points[0]))
            if math.hypot(y*w - z*v, z*u - x*w, x*v - y*u) < .0001:
                raise ValueError(f"Invalid {side} palm orientation")
    if frames[0]["time"] > .16 or previous < 1.84:
        raise ValueError("Incomplete recording")


def import_folder(source, destination):
    takes = {}
    for name in STROKES:
        path = source / (name + ".json")
        if path.is_file():
            data = path.read_bytes()
            try:
                validate(data)
            except (ValueError, KeyError, TypeError, OverflowError) as error:
                raise ValueError(f"{path.name}: {error}") from error
            takes[path.name] = data
    if not takes:
        raise ValueError("No saved tutorial takes found in " + str(source))
    destination.mkdir(parents=True, exist_ok=True)
    for filename, data in takes.items():
        target = destination / filename
        if target.exists() and target.read_bytes() == data:
            print("Already imported:", filename)
            continue
        # Stage on the same volume, outside Assets, so Unity sees only complete JSON files.
        with NamedTemporaryFile(dir=PROJECT, prefix=".swim-take-", delete=False) as pending:
            tmp = Path(pending.name)
        try:
            with tmp.open("wb") as pending:
                pending.write(data)
            os.replace(tmp, target)
        finally:
            tmp.unlink(missing_ok=True)
        print("Imported:", filename)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--from-folder", type=Path, help="Use already exported JSON files instead of ADB")
    parser.add_argument("--serial", help="ADB serial when several headsets are connected")
    args = parser.parse_args()
    if args.from_folder:
        import_folder(args.from_folder, DESTINATION)
    else:
        with TemporaryDirectory() as staging:
            source = Path(staging) / "SwimTakes"
            pull(source, args.serial)
            import_folder(source, DESTINATION)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(error, file=sys.stderr)
        sys.exit(1)
