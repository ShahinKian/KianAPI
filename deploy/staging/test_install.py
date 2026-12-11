import unittest
from install import parse_connection
class InstallTests(unittest.TestCase):
    def test_sql_guard(self):
        good="Server=sql.example.test,1433;Database=KianStagingLibrary;User ID=runtime;Password=fixture;Encrypt=True"
        self.assertEqual(parse_connection(good)["database"],"KianStagingLibrary")
        for bad in [good.replace("KianStagingLibrary","Production"),good+";TrustServerCertificate=true",good+";Database=KianStagingOther",good+";AttachDbFilename=/tmp/x",good.replace("Encrypt=True","Encrypt=False")]:
            with self.assertRaises(ValueError):parse_connection(bad)
if __name__=="__main__":unittest.main()
