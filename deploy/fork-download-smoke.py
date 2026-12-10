"""Confirm actual packages, not SPA HTML, are served from the disposable Docker image."""
import hashlib
import json
import urllib.error
import urllib.request

base = "http://127.0.0.1:18080/downloads/"
with urllib.request.urlopen(base + "manifest.json", timeout=30) as resp:
    assert "no-store" in resp.headers.get("Cache-Control", "")
    manifest = json.load(resp)
assert manifest["schema"] == 1
assert any(p["platform"] == "windows" for p in manifest["apps"])
for package in manifest["apps"]:
    with urllib.request.urlopen(base + package["filename"], timeout=120) as resp:
        digest = hashlib.sha256()
        size = 0
        while chunk := resp.read(1024 * 1024):
            digest.update(chunk)
            size += len(chunk)
        assert size == package["bytes"]
        assert digest.hexdigest() == package["sha256"]
try:
    urllib.request.urlopen(base + "missing.zip", timeout=30)
    raise AssertionError("Missing package returned success")
except urllib.error.HTTPError as error:
    assert error.code == 404
print("Embedded client manifest, binary sizes, SHA256 and missing-file response passed.")
