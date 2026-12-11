"""Copy validated same-run client artifacts into the Docker build's Vite public tree."""
import hashlib
import json
import os
import pathlib
import re
import shutil
import sys

root = pathlib.Path("public/downloads")
root.mkdir(parents=True, exist_ok=True)
commit = os.environ["GITHUB_SHA"]
if not re.fullmatch(r"[a-f0-9]{40}", commit):
    raise SystemExit("Invalid build commit")
version = "0.1.0-preview"
apps = []

def bundle(source, platform, pattern, signed, package_version):
    files = list(pathlib.Path(source).glob(pattern))
    if len(files) != 1:
        raise SystemExit(f"Expected one {platform} artifact, got {len(files)}")
    src = files[0]
    suffix = "exe" if platform == "windows" else "apk"
    prefix = "windows-x64" if platform == "windows" else "android"
    target = root / f"24seven-{prefix}-{commit[:12]}.{suffix}"
    with src.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if platform == "windows":
        checksum = src.with_name(src.name + ".sha256").read_text().split()[0].lower()
        if digest != checksum:
            raise SystemExit("Windows checksum mismatch")
    shutil.copyfile(src, target)
    apps.append(dict(platform=platform, version=package_version, filename=target.name,
                     bytes=target.stat().st_size, sha256=digest, signed=signed))

windows_version = pathlib.Path("bundle-windows/version.txt").read_text().strip()
if not re.fullmatch(r"0\.1\.0\.[0-9]+", windows_version):
    raise SystemExit("Invalid Windows installer version")
bundle("bundle-windows", "windows", "*.exe", False, windows_version)
if pathlib.Path("bundle-android").exists():
    apk_version = pathlib.Path("bundle-android/version.txt").read_text().strip()
    if not re.fullmatch(r"[0-9A-Za-z._-]{1,100}", apk_version):
        raise SystemExit("Invalid Android version")
    bundle("bundle-android", "android", "*.apk", True, apk_version)
(root / "manifest.json").write_text(json.dumps(dict(schema=1, version=version, commit=commit, apps=apps), indent=2) + "\n")
print("Bundled:", ", ".join(p["filename"] for p in apps))
