import importlib.util
import pathlib
import unittest

spec = importlib.util.spec_from_file_location("verify_android_cert", pathlib.Path(__file__).with_name("verify-android-cert.py"))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)

class CertificateTests(unittest.TestCase):
    def test_old_and_new_formats(self):
        for label in ("Signer #1", "V2 Signer:", "V3 Signer:", "V3.1 Signer:"):
            module.verify(f"{label} certificate SHA-256 digest: {'a' * 64}", "a" * 64)

    def test_mismatch_and_absence(self):
        for report in ("", "V2 Signer: certificate SHA-256 digest: " + "b" * 64,
                       "V2 Signer: certificate SHA-256 digest: " + "a" * 64 + "\nV3 Signer: certificate SHA-256 digest: " + "b" * 64):
            with self.assertRaises(ValueError):
                module.verify(report, "a" * 64)

if __name__ == "__main__":
    unittest.main()
