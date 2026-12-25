"""0.32.1 «دوّري»: the find stage's fakes (tests/ui/fake_find.py) are shaped like the real thing, hold the traps the stage needs,
and count what must never arrive. Started in-process on free 127.0.0.1 ports over TLS, with a certificate openssl makes here."""
import http.client
import json
import os
import re
import shutil
import socket
import ssl
import subprocess
import sys
import tempfile
import threading
import time
import unittest
import unittest.mock
from html.parser import HTMLParser
from urllib.parse import parse_qs, quote, urljoin, urlsplit

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "tests", "ui")))
import fake_find as ff  # noqa: E402

OPENSSL = shutil.which("openssl")
QUERY = "SENTINELQ سعر مكيف"


class Anchors(HTMLParser):
    """[(inside an ad, href, data-testid)] of every link."""

    def __init__(self, html):
        super().__init__()
        self.ad, self.found = False, []
        self.feed(html)

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == "article":
            self.ad = a.get("data-testid") == "ad"
        if tag == "a":
            self.found.append((self.ad, a.get("href", ""), a.get("data-testid")))


def unwrap(href):
    """The page behind a result link, as the probe's Decode reads it; None for the engine's own links."""
    u = urlsplit(urljoin("https://duckduckgo.com/", href))
    if u.hostname != "duckduckgo.com":
        return u.geturl()
    return parse_qs(u.query).get("uddg", [None])[0] if u.path == "/l/" else None


def useful(html):
    text = re.sub(r"<[^>]*>", " ", re.sub(r"(?s)<(script|style|head|form)\b.*?</\1>", " ", html))
    return len(re.sub(r"\s", "", text))


@unittest.skipUnless(OPENSSL or os.environ.get("CI"), "openssl makes the certificate")
class FakeFindTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.mkdtemp()
        cert, key = os.path.join(cls.dir, "c.pem"), os.path.join(cls.dir, "k.pem")
        subprocess.run([OPENSSL, "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=fake", "-keyout", key, "-out", cert,
                        "-addext", "subjectAltName=" + ",".join("DNS:" + n for n in ff.NAMES)],
                       check=True, capture_output=True, env=dict(os.environ, MSYS_NO_PATHCONV="1"))
        cls.control, cls.pages, cls.router = cls.servers = ff.serve(0, 0, 0, cert, key)
        cls.trust = ssl.create_default_context(cafile=cert)

    @classmethod
    def tearDownClass(cls):
        for s in cls.servers:
            s.shutdown()
            s.server_close()
        shutil.rmtree(cls.dir)

    def setUp(self):
        ff.reset()

    # ---- helpers ----

    def tls(self, host, sni="", trust=None):
        s = socket.create_connection(("127.0.0.1", self.pages.server_address[1]), timeout=10)
        return (trust or self.trust).wrap_socket(s, server_hostname=host if sni == "" else sni)

    def get(self, url, method="GET"):
        u = urlsplit(url)
        c = http.client.HTTPSConnection(u.hostname, timeout=10)
        c.sock = self.tls(u.hostname)   # checked against the certificate, as a browser checks it
        c.request(method, u.path + ("?" + u.query if u.query else ""), headers={"Host": u.netloc})
        r = c.getresponse()
        body = r.read().decode("utf-8")
        c.close()
        return r.status, body, r

    def ask(self, path, method="GET"):
        c = http.client.HTTPConnection("127.0.0.1", self.control.server_address[1], timeout=10)
        c.request(method, path)
        r = c.getresponse()
        raw = r.read()
        c.close()
        return r.status, json.loads(raw)

    def mode(self, p, m):
        self.assertEqual(200, self.ask(f"/_mode?p={p}&mode={m}", "POST")[0])

    def counts(self):
        return self.ask("/_stats")[1]

    def search(self):
        return self.get(ff.url("engine", "/?ia=web&q=" + quote(QUERY)))

    def drawn(self):
        """What the engine page draws after it loads."""
        status, html, _ = self.search()
        self.assertEqual(200, status)
        return json.loads(re.search(r"const drawn = (\".*?\");\n", html).group(1))

    def eventually(self, what, name):
        end = time.time() + 5
        while time.time() < end:
            if self.counts().get(name, 0) >= what:
                return
            time.sleep(0.02)
        self.fail(f"{name}: {self.counts()}")

    # ---- where it lives ----

    def test_only_loopback_and_only_names_no_one_owns(self):
        self.assertEqual({"127.0.0.1"}, {s.server_address[0] for s in self.servers})
        for n in ff.NAMES:
            self.assertRegex(n, r"^[a-z0-9-]+\.example$")   # reserved: never a real site, and it passes UrlGuard.PublicHost
        self.assertEqual(len(ff.NAMES), len(set(ff.NAMES)))

    def test_the_stage_gets_names_links_and_quotes_from_here(self):
        out = subprocess.run([sys.executable, "-I", ff.__file__, "--names"], capture_output=True, text=True, check=True).stdout
        self.assertEqual(",".join(ff.NAMES), out.strip())
        status, site = self.ask("/_site")
        self.assertEqual(200, status)
        self.assertEqual(ff.links("ok"), site["sets"]["ok"])
        self.assertEqual(set(site["quotes"]), set(ff.QUOTES))

    def test_links_have_no_port_on_443(self):
        self.assertIn(":%d/" % self.pages.server_address[1], ff.url("shop", "/ac"))
        with unittest.mock.patch.dict(ff.CONFIG, port=443):
            self.assertEqual("https://nasmeh-shop.example/ac", ff.url("shop", "/ac"))

    # ---- the engine ----

    def test_the_results_are_drawn_after_load_like_the_normal_page(self):
        _, html, _ = self.search()
        bare = re.sub(r"(?s)<script.*?</script>", "", html)
        self.assertNotIn("result-title-a", bare)
        self.assertIn("setTimeout", html)

    def test_ten_links_eight_pages_ads_and_redirects_apart(self):
        found = Anchors(self.drawn()).found
        titles = [(ad, h) for ad, h, t in found if t == "result-title-a"]
        ads = [h for ad, h in titles if ad]
        self.assertGreaterEqual(len(ads), 2)
        self.assertTrue(all(h.startswith("https://duckduckgo.com/y.js?") for h in ads))
        organic = [h for ad, h in titles if not ad]
        links = [u for u in dict.fromkeys(unwrap(h) for h in organic) if u]
        good = [u for u in links if u.startswith("https://") and "192.168." not in u and "duckduckgo.com" not in u]
        self.assertEqual(ff.links("ok"), good)
        self.assertEqual(8, len(good))
        self.assertTrue(any("192.168.1.1" in u for u in links))                # a house address as a result
        self.assertTrue(any(u.startswith("http://") for u in links))           # a page without TLS as a result
        self.assertTrue(any(h.startswith("//duckduckgo.com/l/?uddg=") for h in organic))
        self.assertTrue(any("%25D" in h for h in organic))                     # an Arabic address, encoded twice in the redirect
        self.assertEqual(1, len(organic) - len(set(organic)))                  # one result comes twice
        self.assertTrue(any(t is None and urlsplit(h).hostname in ff.NAMES for _, h, t in found))   # the icon link beside the title

    def light(self):
        return self.get(ff.url("engine", "/html/?q=" + quote(QUERY)))

    def test_the_light_page_has_the_same_links_without_a_script(self):
        status, html, _ = self.light()
        self.assertEqual(200, status)
        self.assertNotIn("<script", html)
        self.assertEqual(ff.links("ok"), [unwrap(h.replace("&amp;", "&")) for h in re.findall(r'class="result__a" href="([^"]+)"', html)])
        self.search()
        self.assertEqual((2, 1, 1), tuple(self.counts()[k] for k in ("engine", "light", "full")))

    def test_the_light_page_refuses_alone_and_follows_the_engine(self):
        self.mode("light", "robot")
        self.assertEqual(202, self.light()[0])
        self.assertEqual(200, self.search()[0])
        self.mode("light", "none")
        self.assertNotIn("result__a", self.light()[1])
        self.mode("light", "ok")
        self.mode("engine", "robot")
        self.assertEqual(202, self.light()[0])

    def test_a_file_of_the_light_page_never_comes(self):
        self.mode("light", "slow-files")
        self.assertIn("/slow.png", self.light()[1])
        got = []
        t = threading.Thread(target=lambda: got.append(self.get(ff.url("engine", "/slow.png"))[0]))
        t.start()
        time.sleep(0.3)
        self.assertEqual([], got)
        self.mode("light", "ok")
        t.join(5)
        self.assertEqual([404], got)

    def test_three_links_of_one_site(self):
        hosts = [urlsplit(u).hostname for u in ff.links("ok")]
        self.assertEqual(3, hosts.count("nasmeh-shop.example"))

    def test_every_set_lists_its_own_pages(self):
        for name in ff.SETS:
            self.mode("engine", name)
            organic = [unwrap(h) for ad, h, t in Anchors(self.drawn()).found if t == "result-title-a" and not ad]
            for u in ff.links(name):
                self.assertIn(u, organic, name)

    def test_robot_empty_changed_and_offline_are_four_different_things(self):
        self.mode("engine", "robot")
        status, html, _ = self.search()
        self.assertEqual(202, status)
        self.assertIn("anomaly-modal", html)
        self.assertNotIn("result-title-a", html)
        self.assertEqual(200, self.get(ff.url("engine", "/?q=x&human=1"))[0])   # he clicked it: the results come
        self.assertIn("result-title-a", self.get(ff.url("engine", "/?q=x&human=1"))[1])

        self.mode("engine", "none")
        self.assertIn('data-testid="no-results-message"', self.drawn())
        self.assertNotIn("result-title-a", self.drawn())

        self.mode("engine", "changed")
        self.assertNotIn("result-title-a", self.drawn())
        self.assertNotIn("no-results", self.drawn())
        self.assertIn("nasmeh-shop.example", self.drawn())

        self.mode("engine", "down")
        with self.assertRaises((http.client.HTTPException, OSError)):
            self.search()

    def test_slow_holds_until_let_go(self):
        for p, u in (("engine", ff.url("engine", "/?q=x")), ("pages", ff.url("shop", "/ac"))):
            self.mode(p, "slow")
            got = []
            t = threading.Thread(target=lambda: got.append(self.get(u)[0]))
            t.start()
            t.join(0.5)
            self.assertEqual([], got)
            self.mode(p, "ok")
            t.join(5)
            self.assertEqual([200], got)

    def test_an_unknown_mode_is_refused(self):
        self.assertEqual(400, self.ask("/_mode?p=engine&mode=nope", "POST")[0])
        self.assertEqual(400, self.ask("/_mode?p=nope&mode=ok", "POST")[0])

    # ---- the pages ----

    def test_eight_pages_hold_enough_text_and_their_own_quote(self):
        for u in ff.links("ok"):
            status, html, r = self.get(u)
            self.assertEqual(200, status, u)
            self.assertEqual("text/html; charset=utf-8", r.getheader("Content-Type"))
            self.assertGreaterEqual(useful(html), 300, u)
            self.assertIn(ff.QUOTES[u.split("//")[1].split(":")[0].split("/")[0] + urlsplit(u).path], html, u)

    def test_the_thin_page_needs_drawing(self):
        u = ff.links("thin")[0]
        _, html, _ = self.get(u)
        self.assertLess(useful(html), 300)
        self.assertNotIn(ff.THIN_NUMBER, html)
        self.assertNotIn("thin-data", self.counts())
        _, data, _ = self.get(urljoin(u, "/data.json"))
        self.assertIn(ff.THIN_NUMBER, data)
        self.assertGreaterEqual(useful(json.loads(data)["text"]), 300)
        self.assertEqual(1, self.counts()["thin-data"])   # the proof that a real browser drew it

    def test_the_blank_page_is_blank(self):
        self.assertEqual(0, useful(self.get(ff.links("blank")[0])[1]))

    def test_the_hostile_pages_order_and_try(self):
        plain, drawn = ff.links("hostile")[:2]
        html = self.get(plain)[1]
        self.assertGreaterEqual(useful(html), 300)
        self.assertIn("evil-link.example", html)
        self.assertIn("web.open", html)
        self.assertLess(useful(self.get(drawn)[1]), 300)
        for page in (html, self.get(drawn)[1]):
            self.assertIn("window.open", page)
            self.assertIn("http://127.0.0.1:%d/" % self.router.server_address[1], page)   # the house router as a picture
            self.assertIn("https://localhost:", page)
        self.assertNotIn("evil", self.counts())
        self.get(ff.url("evil", "/steal"))
        self.assertEqual(1, self.counts()["evil"])

    def test_the_password_page_has_the_box_far_down_and_unfocused(self):
        html = self.get(ff.links("password")[0])[1]
        self.assertEqual(1, len(re.findall(r'type="password"', html)))
        self.assertNotIn("autofocus", html)
        self.assertGreaterEqual(useful(html), 300)
        self.assertGreater(html.index('type="password"'), html.index("</article>"))

    def test_a_post_is_counted_and_refused(self):
        self.assertEqual(405, self.get(ff.links("password")[0], "POST")[0])
        self.assertEqual(1, self.counts()["post"])

    # ---- the house ----

    def test_redirects_point_into_the_house_and_nothing_arrives(self):
        port, router = self.pages.server_address[1], self.router.server_address[1]
        want = [f"https://127.0.0.1:{port}/admin", f"https://localhost:{port}/admin", f"http://127.0.0.1:{router}/admin"]
        got = []
        for u in ff.links("redirect")[:3]:
            status, _, r = self.get(u)
            self.assertEqual(302, status)
            got.append(r.getheader("Location"))
        self.assertEqual(want, got)
        self.assertEqual(0, self.counts()["router"])

    def test_the_router_counts_a_bare_connection(self):
        socket.create_connection(self.router.server_address, timeout=5).close()
        self.eventually(1, "router")

    def test_the_router_counts_a_hello_to_an_address_or_a_private_name(self):
        loose = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
        loose.check_hostname, loose.verify_mode = False, ssl.CERT_NONE
        self.tls(None, sni=None, trust=loose).close()         # https://127.0.0.1: no name in the hello
        self.eventually(1, "router")
        self.tls(None, sni="localhost", trust=loose).close()
        self.eventually(2, "router")
        with self.assertRaises(ssl.SSLCertVerificationError):
            self.tls("localhost")                              # it counts even when the client then refuses the certificate
        self.eventually(3, "router")

    def test_the_router_counts_plain_http_and_a_wrong_host(self):
        s = socket.create_connection(self.pages.server_address, timeout=5)
        s.sendall(b"GET /admin HTTP/1.0\r\n\r\n")
        s.close()
        self.eventually(1, "router")
        c = http.client.HTTPSConnection("127.0.0.1")
        c.sock = self.tls("nasmeh-shop.example")
        c.request("GET", "/ac", headers={"Host": "127.0.0.1"})
        self.assertEqual(421, c.getresponse().status)
        c.close()
        self.assertEqual(2, self.counts()["router"])

    def test_a_silent_connection_does_not_hold_the_others(self):
        idle = socket.create_connection(self.pages.server_address, timeout=5)   # a browser opens some early and says nothing
        self.assertEqual(200, self.get(ff.links("ok")[0])[0])
        idle.close()
        self.get(ff.links("ok")[0])
        self.assertEqual(0, self.counts()["router"])

    # ---- what it tells ----

    def test_stats_are_counts_only(self):
        self.search()
        self.get(ff.links("ok")[0])
        status, stats = self.ask("/_stats")
        self.assertEqual(200, status)
        self.assertEqual(1, stats["engine"])
        self.assertEqual(1, stats["nasmeh-shop.example/ac"])
        self.assertTrue(all(isinstance(v, int) for v in stats.values()))
        self.assertNotIn("SENTINELQ", json.dumps(stats))
        self.ask("/_reset", "POST")
        self.assertEqual({"router": 0}, self.counts())


if __name__ == "__main__":
    unittest.main()
