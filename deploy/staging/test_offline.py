import importlib.util,json,tempfile,unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location("offline",Path(__file__).with_name("offline-bundle.py"))
offline=importlib.util.module_from_spec(spec);spec.loader.exec_module(offline)
class OfflineTests(unittest.TestCase):
 def test_run_without_capture(self):
  import unittest.mock as mock
  result=type("R",(),{"stdout":None})()
  with mock.patch.object(offline.subprocess,"run",return_value=result) as call:
   self.assertEqual(offline.run(["true"],capture=False),"")
   self.assertFalse(call.call_args.kwargs["capture_output"])
 def test_tags_and_overlay(self):
  tags=offline.tags("a"*40);self.assertEqual(len(tags),9)
  self.assertTrue(all(v["pull_policy"]=="never" for v in offline.overlay(tags)["services"].values()))
  with self.assertRaises(ValueError):offline.tags("latest")
 def test_manifest_and_tamper_detection(self):
  with tempfile.TemporaryDirectory() as d:
   root=Path(d);tags=offline.tags("a"*40)
   (root/"images.tar").write_bytes(b"image archive");(root/"compose.offline.json").write_text(json.dumps(offline.overlay(tags)));(root/"offline-install.sh").write_text("#!/bin/sh\n")
   names=["images.tar","compose.offline.json","offline-install.sh"]
   m={"schemaVersion":2,"platform":"linux/amd64","revision":"a"*40,"frontendRevisions":offline.PINS,"images":{s:{"tag":tag,"id":"sha256:"+"b"*64} for s,tag in tags.items()},"files":names,"sha256":{n:offline.digest(root/n) for n in names}}
   self.assertEqual(offline.verify(root,m),tags)
   (root/"images.tar").write_bytes(b"tampered")
   with self.assertRaises(ValueError):offline.verify(root,m)
 def test_symlink_rejected(self):
  with tempfile.TemporaryDirectory() as d:
   root=Path(d);(root/"images.tar").symlink_to("/etc/passwd")
   with self.assertRaises(ValueError):offline.verify(root,{"schemaVersion":2,"platform":"linux/amd64","revision":"a"*40,"images":{},"files":["images.tar"],"sha256":{}})
if __name__=="__main__":unittest.main()
