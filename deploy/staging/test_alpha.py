import importlib.util
import unittest
from pathlib import Path
from install import PINS

spec = importlib.util.spec_from_file_location("alpha_check", Path(__file__).with_name("alpha-check.py"))
alpha = importlib.util.module_from_spec(spec)
spec.loader.exec_module(alpha)

class AlphaTests(unittest.TestCase):
    def test_status_formats(self):
        row = '{"Service":"redis","State":"running","Health":"healthy"}'
        self.assertEqual(alpha.parse_ps(row), alpha.parse_ps("[" + row + "]"))
        self.assertTrue(alpha.service_status(alpha.parse_ps(row), ["redis"])["redis"])
        self.assertFalse(alpha.service_status(alpha.parse_ps(row + "\n" + row), ["redis"])["redis"])
        self.assertFalse(alpha.service_status([], ["redis"])["redis"])
        self.assertFalse(alpha.service_status([{"Service":"redis","State":"running"}], ["redis"])["redis"])
    def test_evidence_bound_to_revision(self):
        manifest = {"gitCommit":"a"*40, "frontendRevisions":PINS}
        evidence = dict(manifest, checks={})
        self.assertFalse(any(alpha.verify_evidence(manifest, evidence).values()))
        evidence["checks"]["worker_disk_quota"] = {"passed":True,"reference":"operator drill"}
        self.assertTrue(alpha.verify_evidence(manifest, evidence)["worker_disk_quota"])
        evidence["checks"]["worker_disk_quota"]["reference"] = ""
        self.assertFalse(alpha.verify_evidence(manifest, evidence)["worker_disk_quota"])
        with self.assertRaises(ValueError):
            alpha.verify_evidence(manifest, dict(evidence, gitCommit="b"*40))

if __name__ == "__main__":
    unittest.main()
