import importlib.util
import unittest
from pathlib import Path
from migrate import inventory
spec=importlib.util.spec_from_file_location("runner",Path(__file__).with_name("apply-migrations.py"))
runner=importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)

class MigrationTests(unittest.TestCase):
    def test_inventory_and_guards(self):
        for entry in inventory():
            header,checks=runner.build(entry["context"],"KianStagingTest",entry["files"])
            self.assertEqual(len(checks),len(entry["files"]))
            self.assertIn("sp_getapplock","\n".join(header))
            self.assertIn("Completed=0","\n".join(header))
            self.assertIn("Applied migration changed","\n".join(header))
    def test_database_scope(self):
        for name in ["master","Production","KianStaging","KianStagingX;DROP"]:
            with self.assertRaises(ValueError):runner.build("Library",name,[])
    def test_hash_mismatch(self):
        entry=inventory()[0]
        files=[dict(entry["files"][0],sha256="0"*64)]
        with self.assertRaises(ValueError):runner.build(entry["context"],"KianStagingTest",files)

if __name__=="__main__":unittest.main()
