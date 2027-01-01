import unittest
from install import parse_connection
from preflight import bootstrap_configuration_valid
class InstallTests(unittest.TestCase):
    def test_bootstrap_policy(self):
        self.assertTrue(bootstrap_configuration_valid("",""))
        self.assertTrue(bootstrap_configuration_valid("Ab12!xyz","09123456789"))
        for password,phone in [("Ab12!xy","09123456789"),("Ab12!xyz","0912345678"),("Ab12!xyz","091234567890"),("Ab12!xyz","08123456789"),("Ab12!xyz","+989123456789"),("Ab12!xyz","۰۹۱۲۳۴۵۶۷۸۹"),("Ab12!xyz",""),("","09123456789")]:
            self.assertFalse(bootstrap_configuration_valid(password,phone))
    def test_sql_guard(self):
        good="Server=sql.example.test,1433;Database=KianStagingLibrary;User ID=runtime;Password=fixture;Encrypt=True"
        self.assertEqual(parse_connection(good)["database"],"KianStagingLibrary")
        for bad in [good.replace("KianStagingLibrary","Production"),good+";TrustServerCertificate=true",good+";Database=KianStagingOther",good+";AttachDbFilename=/tmp/x",good.replace("Encrypt=True","Encrypt=False")]:
            with self.assertRaises(ValueError):parse_connection(bad)
if __name__=="__main__":unittest.main()
