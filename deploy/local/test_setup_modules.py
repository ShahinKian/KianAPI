import argparse
import unittest
from unittest.mock import patch
from setup_modules import plan, provision

class WindowsSetupTests(unittest.TestCase):
    def test_invalid_prefix_is_rejected(self):
        for prefix in ("master", "KianStagingLocal;DROP", "KianStagingProduction"):
            with self.assertRaises(ValueError):
                plan(prefix)

    def test_full_inventory(self):
        entries = plan("KianStagingLocalTest")
        self.assertEqual(len(entries), 10)
        self.assertEqual(len({db for _, db, _, _ in entries}), 10)
        self.assertTrue(all(checks and "Completed=0" in "\n".join(header) for _, _, header, checks in entries))

    def test_requires_confirmation_without_writes(self):
        args = argparse.Namespace(apply=True, prefix="KianStagingLocal", confirm_prefix=None)
        with patch("setup_modules.execute") as call:
            with self.assertRaises(ValueError):
                provision(args, [])
            call.assert_not_called()

    def test_only_dedicated_database_creation(self):
        args = argparse.Namespace(apply=True, prefix="KianStagingLocal", confirm_prefix="KianStagingLocal")
        entry = ("Library", "KianStagingLocalLibrary", [], [(1, "file", "hash", "sql")])
        calls = []
        with patch("setup_modules.runner.apply_plan") as migrate:
            provision(args, [entry], lambda a, db, sql: calls.append((db, sql)))
            self.assertEqual(calls[0][0], "master")
            self.assertIn("CREATE DATABASE [KianStagingLocalLibrary]", calls[0][1])
            self.assertNotIn("DROP", calls[0][1])
            migrate.assert_called_once()

if __name__ == "__main__":
    unittest.main()
