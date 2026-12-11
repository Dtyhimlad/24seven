"""Verify every reported APK signing certificate against the expected project certificate."""
import re
import sys
from pathlib import Path

def verify(report: str, expected: str) -> None:
    expected = expected.strip().lower()
    if not re.fullmatch(r"[a-f0-9]{64}", expected):
        raise ValueError("Invalid expected SHA-256 certificate digest")
    # Older apksigner: Signer #1 certificate SHA-256 digest: ...
    # Newer apksigner: V2 Signer / V3 Signer certificate SHA-256 digest: ...
    lines = [line for line in report.splitlines()
             if re.search(r"\bcertificate SHA-256 digest:", line, re.IGNORECASE)]
    if not lines:
        raise ValueError("No signing certificate SHA-256 reported by apksigner")
    for line in lines:
        match = re.fullmatch(
            r"\s*(?:V\d+(?:\.\d+)?\s+)?Signer(?:\s+#\d+)?\s*:\s*certificate SHA-256 digest:\s*([a-f0-9]{64})\s*",
            line, re.IGNORECASE)
        if not match:
            match = re.fullmatch(
                r"\s*Signer #\d+ certificate SHA-256 digest:\s*([a-f0-9]{64})\s*",
                line, re.IGNORECASE)
        if not match or match[1].lower() != expected:
            raise ValueError("Unexpected APK signing certificate or certificate report format")

if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: verify-android-cert.py REPORT EXPECTED_SHA256")
    try:
        verify(Path(sys.argv[1]).read_text(encoding="utf-8"), sys.argv[2])
    except ValueError as exc:
        raise SystemExit(str(exc))
    print("APK signing certificate SHA-256 matches the expected keystore.")
