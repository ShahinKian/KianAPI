import importlib.util
import unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location("render_proxy",Path(__file__).with_name("render-proxy.py"))
mod=importlib.util.module_from_spec(spec)
spec.loader.exec_module(mod)
class ProxyTests(unittest.TestCase):
    def setUp(self):
        self.env={"KIAN_ADMIN_ORIGIN":"https://admin.example.test","KIAN_MEDIA_ORIGIN":"https://media.example.test","KIAN_LEARNING_ORIGIN":"https://learning.example.test"}
    def test_routes(self):
        config=mod.render(self.env)
        for port in (3000,3001,3002):
            self.assertIn("proxy_pass http://127.0.0.1:"+str(port)+";",config)
        for port in (5000,5001,5002,1433,5432):
            self.assertNotIn("proxy_pass http://127.0.0.1:"+str(port)+";",config)
        self.assertEqual(config.count("access_log off;"),3)
        self.assertEqual(config.count("proxy_set_header X-Forwarded-For $remote_addr;"),3)
    def test_reject(self):
        for origin in ["http://admin.example.test","https://admin.example.test:443","https://admin.example.test/a","https://user@admin.example.test","https://admin.example.test?x=1","https://admin.example.test\n;","https://127.0.0.1","https://media.example.test"]:
            with self.subTest(origin=origin):
                with self.assertRaises(ValueError):mod.render({**self.env,"KIAN_ADMIN_ORIGIN":origin})
        with self.assertRaises(ValueError):mod.render(self.env,"/etc/../tmp")
if __name__=="__main__":unittest.main()
