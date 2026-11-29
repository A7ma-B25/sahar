"""0.21.1 «باب Claude»: Sahar.mcpb, the official MCP Bundle Claude Desktop installs in one click (spec: the MCPB
MANIFEST.md, manifest_version 0.3; checked again in CI by the pinned official CLI's validate and pack). The manifest is
the one that ships: a binary server started from the bundle's own folder, Windows only, her name, her version, her
icon, exactly the link's tools; the CLI is pinned with its lockfile; the setup, the zip and the release carry it."""
import json
import os
import re
import struct
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding="utf-8-sig") as f:
        return f.read()


class ManifestTests(unittest.TestCase):
    def setUp(self):
        self.m = json.loads(read("packaging", "mcpb", "manifest.json"))

    def test_required_fields_and_version_is_sahars(self):
        version = re.search(r"<Version>([^<]+)</Version>", read("Directory.Build.props")).group(1)
        self.assertEqual("0.3", self.m["manifest_version"])
        self.assertEqual("sahar", self.m["name"])
        self.assertEqual(version, self.m["version"])
        self.assertTrue(self.m["description"])
        self.assertTrue(self.m["author"]["name"])

    def test_display_name_her_two_names_no_emoji(self):
        name = self.m["display_name"]
        self.assertEqual("Sahar · سَحَر", name)
        self.assertFalse(any(ord(c) > 0xFFFF or 0x2600 <= ord(c) <= 0x27BF for c in name))

    def test_binary_server_started_from_the_bundle_folder(self):
        s = self.m["server"]
        self.assertEqual("binary", s["type"])
        self.assertEqual("server/Sahar.Link.exe", s["entry_point"])
        self.assertEqual("${__dirname}/server/Sahar.Link.exe", s["mcp_config"]["command"])
        self.assertEqual([], s["mcp_config"]["args"])
        self.assertEqual({}, s["mcp_config"]["env"])   # nothing of his travels in the bundle

    def test_windows_only(self):
        self.assertEqual({"platforms": ["win32"]}, self.m["compatibility"])

    def test_icon_is_hers_512_png(self):
        self.assertEqual("icon.png", self.m["icon"])
        with open(os.path.join(ROOT, "packaging", "mcpb", "icon.png"), "rb") as f:
            png = f.read()
        self.assertEqual(b"\x89PNG\r\n\x1a\n", png[:8])
        self.assertEqual((512, 512), struct.unpack(">II", png[16:24]))

    def test_tools_are_exactly_the_links_catalog(self):
        cs = read("src", "Sahar.Core", "Link", "LinkContract.cs")
        names = re.findall(r'new\("(sahar_\w+)", LinkKind\.', cs)
        self.assertEqual(names, [t["name"] for t in self.m["tools"]])
        self.assertIn("sahar_windows", names)
        self.assertFalse(self.m["tools_generated"])


class PinnedCliTests(unittest.TestCase):
    def test_the_official_cli_is_pinned_with_its_lockfile(self):
        pkg = json.loads(read("packaging", "mcpb", "cli", "package.json"))
        self.assertEqual({"@anthropic-ai/mcpb": "2.1.2"}, pkg["devDependencies"])
        lock = json.loads(read("packaging", "mcpb", "cli", "package-lock.json"))
        entry = lock["packages"]["node_modules/@anthropic-ai/mcpb"]
        self.assertEqual("2.1.2", entry["version"])
        self.assertTrue(entry["integrity"].startswith("sha512-"))
        self.assertTrue(all(v.get("resolved", "https://registry.npmjs.org/").startswith("https://registry.npmjs.org/")
                            for k, v in lock["packages"].items() if k))

    def test_pack_uses_npm_ci_validate_and_checks_the_contents(self):
        ps = read("packaging", "mcpb", "pack.ps1")
        self.assertIn("npm ci --ignore-scripts", ps)
        self.assertIn("node $mcpb validate", ps)
        self.assertIn("node $mcpb pack $stage $Out", ps)
        self.assertIn("'icon.png,manifest.json,server/Sahar.Link.exe'", ps)
        self.assertIn("if ($got -ne '2.1.2')", ps)


class ShippedTests(unittest.TestCase):
    def test_both_workflows_pack_it_beside_the_engine(self):
        for wf in ("ui-test.yml", "test-build.yml"):
            yml = read(".github", "workflows", wf)
            self.assertIn("./packaging/mcpb/pack.ps1", yml, wf)
            self.assertIn("-Out artifacts/engine/Sahar.mcpb", yml, wf)

    def test_setup_installs_it_and_uninstall_removes_it(self):
        iss = read("packaging", "installer", "Sahar.iss")
        files = re.search(r"(?ms)^\[Files\]\n(.*?)^\[", iss.replace("\r\n", "\n")).group(1)
        self.assertIn(r'Source: "{#EngineDir}\Sahar.mcpb"; DestDir: "{app}"; Flags: ignoreversion', files)
        self.assertNotIn("uninsneveruninstall", files)   # [Files] entries are removed by the uninstall
        self.assertIn("'Sahar.mcpb'", read("packaging", "installer", "build.ps1"))

    def test_zip_and_release_carry_it(self):
        yml = read(".github", "workflows", "test-build.yml")
        self.assertIn("Copy-Item artifacts/engine/Sahar.mcpb $dir", yml)
        self.assertIn("Sahar.Link.exe,Sahar.mcpb,Sahar.Mind.exe", yml)
        create = re.search(r"gh release create test-build[^\n]*", yml).group(0)
        self.assertIn("artifacts/engine/Sahar.mcpb", create)


if __name__ == "__main__":
    unittest.main()
