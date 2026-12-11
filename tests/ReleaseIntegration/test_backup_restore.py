import importlib.util,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,ROOT/path); module=importlib.util.module_from_spec(spec); spec.loader.exec_module(module); return module
backup=load("kian_backup","deploy/staging/backup.py")
restore=load("kian_restore","deploy/staging/restore.py")
class BackupRestoreTests(unittest.TestCase):
    def test_trusted_master_connection(self):
        value="Server=sql.example.test,1433;Database=master;User Id=backup;Password=secret;Encrypt=true;TrustServerCertificate=false"
        self.assertEqual(backup.parse_connection(value,"master")["database"],"master")
    def test_reject_untrusted_or_wrong_master(self):
        for value in ["Server=sql;Database=master;User Id=x;Password=y;Encrypt=false","Server=sql;Database=KianStagingAuth;User Id=x;Password=y;Encrypt=true","Server=sql;Database=master;User Id=x;Password=y;Encrypt=true;TrustServerCertificate=true"]:
            with self.subTest(value=value),self.assertRaises(ValueError): backup.parse_connection(value,"master")
    def test_backup_directory_is_absolute_and_normalized(self):
        self.assertEqual(backup.safe_sql_dir("/var/opt/mssql/backup"),"/var/opt/mssql/backup")
        for value in ["relative","/var/../tmp","/var/opt/mssql/backup;DROP"]:
            with self.subTest(value=value),self.assertRaises(ValueError): backup.safe_sql_dir(value)
    def test_restore_target_is_never_live_database_name(self):
        for value in ["KianStagingAuth","master","KianRestoreTest_Auth;DROP","../KianRestoreTest_A"]:
            with self.subTest(value=value): self.assertFalse(restore.TARGET_RE.fullmatch(value))
        self.assertTrue(restore.TARGET_RE.fullmatch("KianRestoreTest_Auth"))
    def test_backup_filename_is_constrained(self):
        for value in ["KianStagingAuth_20261211T123456Z.bak","../../master.bak","master.bak"]:
            with self.subTest(value=value): self.assertEqual(bool(restore.FILE_RE.fullmatch(value)),value.startswith("KianStaging") and value.endswith(".bak") and ".." not in value)
if __name__=="__main__": unittest.main()
