import importlib.util
import json
import tempfile
import unittest
from pathlib import Path
spec = importlib.util.spec_from_file_location("offline", Path(__file__).with_name("offline-bundle.py"))
offline = importlib.util.module_from_spec(spec)
spec.loader.exec_module(offline)
class OfflineTests(unittest.TestCase):
    def test_integrity_and_inventory(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            tags = offline.tags("a"*40)
            (root/"images.tar").write_bytes(b"fixture")
            (root/"compose.offline.json").write_text(json.dumps(offline.overlay(tags)))
            m = {"schemaVersion":1,"platform":"linux/amd64","revision":"a"*40,
                 "images":{s:{"tag":t,"id":"sha256:"+"b"*64} for s,t in tags.items()},
                 "sha256":{n:offline.digest(root/n) for n in ("images.tar","compose.offline.json")}}
            self.assertEqual(offline.verify(root,m),tags)
            (root/"images.tar").write_bytes(b"changed")
            with self.assertRaises(ValueError): offline.verify(root,m)
    def test_never_pull(self):
        self.assertTrue(all(x["pull_policy"]=="never" for x in offline.overlay(offline.tags("a"*40))["services"].values()))
        with self.assertRaises(ValueError): offline.tags("latest")
if __name__=="__main__": unittest.main()
