import importlib.util
import unittest
from pathlib import Path
spec = importlib.util.spec_from_file_location("storage_smoke", Path(__file__).with_name("media-storage-smoke.py"))
smoke = importlib.util.module_from_spec(spec)
spec.loader.exec_module(smoke)
class StorageTests(unittest.TestCase):
    def test_empty_version_response(self):
        self.assertEqual(smoke.parse_versioning(""), {})
        self.assertEqual(smoke.parse_versioning("{}"), {})
        self.assertEqual(smoke.parse_versioning('{"Status":"Enabled"}')["Status"], "Enabled")
        for bad in ("[]", "null", "invalid"):
            with self.assertRaises(ValueError):
                smoke.parse_versioning(bad)
    def test_guard(self):
        a,b = "kian-alpha-test-source","kian-alpha-test-recovery"
        smoke.validate("https://storage.example.test",a,b)
        smoke.validate("http://127.0.0.1:19000",a,b,True)
        for endpoint,source,recovery,local in [
            ("http://127.0.0.1:19000",a,b,False),("http://example.test:19000",a,b,True),
            ("https://user:pass@example.test",a,b,False),("https://example.test",a,a,False),
            ("https://example.test","production",b,False)]:
            with self.assertRaises(ValueError):
                smoke.validate(endpoint,source,recovery,local)
if __name__ == "__main__":
    unittest.main()
