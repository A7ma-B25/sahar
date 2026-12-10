"""0.27 «جارفيس»: the jarvis stage's fake Hermes (tests/ui/fake_hermes.py) speaks the Runs API as HermesClient reads it, and
each scenario behaves as the stage expects. Started in-process on ephemeral 127.0.0.1 ports; the page is plain http here
(the stage serves it over TLS with its own certificate)."""
import http.client
import json
import os
import sys
import threading
import time
import unittest

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "tests", "ui")))
import fake_hermes as fh  # noqa: E402

KEY = "hermes-test-key"
P = "/p/sahar-research/v1/"


class FakeHermesTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.hermes, cls.page = fh.serve(0, KEY, 0, "mic-reviews.example.com")
        cls.port = cls.hermes.server_address[1]
        cls.page_port = cls.page.server_address[1]

    @classmethod
    def tearDownClass(cls):
        for s in (cls.hermes, cls.page):
            s.shutdown()
            s.server_close()

    def setUp(self):
        fh.reset()

    # ---- helpers ----

    def call(self, method, path, body=None, key=KEY, headers=None, port=None):
        c = http.client.HTTPConnection("127.0.0.1", port or self.port, timeout=10)
        h = dict(headers or {})
        if key is not None:
            h["Authorization"] = "Bearer " + key
        data = None
        if body is not None:
            data = json.dumps(body, ensure_ascii=False).encode("utf-8") if not isinstance(body, bytes) else body
            h["Content-Type"] = "application/json"
        c.request(method, path, body=data, headers=h)
        r = c.getresponse()
        raw = r.read()
        c.close()
        return r.status, (json.loads(raw) if raw and r.getheader("Content-Type", "").startswith("application/json") else raw)

    def start(self, key="sahar-aaaaaaaaaaaa-1", text="SENTINELQ أحسن مايك؟", session="sahar-aaaaaaaaaaaa"):
        st, b = self.call("POST", P + "runs", {"input": text, "instructions": "x", "session_id": session}, headers={"Idempotency-Key": key})
        self.assertIn(st, (200, 202), b)
        return b["run_id"]

    def test_start_answers_the_docs_shape(self):
        st, b = self.call("POST", P + "runs", {"input": "q", "instructions": "x"}, headers={"Idempotency-Key": "sahar-eeeeeeeeeeee-1"})
        self.assertEqual((202, "started"), (st, b["status"]))   # {"run_id", "status": "started"}
        self.assertEqual({"run_id", "status"}, set(b))

    def stream(self, run, until=("run.completed", "run.interrupted"), max_s=10.0, stop_after=None):
        """The SSE events (type, data) as HermesEvents reads them; keepalives counted apart."""
        c = http.client.HTTPConnection("127.0.0.1", self.port, timeout=max_s)
        c.request("GET", P + f"runs/{run}/events", headers={"Authorization": "Bearer " + KEY, "Accept": "text/event-stream"})
        r = c.getresponse()
        self.assertEqual(200, r.status)
        self.assertEqual("text/event-stream", r.getheader("Content-Type"))
        events, keepalives, name, deadline = [], 0, None, time.time() + max_s
        try:
            while time.time() < deadline:
                line = r.fp.readline()
                if not line:
                    break
                line = line.decode("utf-8").rstrip("\n")
                if line.startswith(":"):
                    keepalives += 1
                    if stop_after == "keepalive":
                        break
                elif line.startswith("event:"):
                    name = line[6:].strip()
                elif line.startswith("data:"):
                    data = json.loads(line[5:].strip())
                    self.assertEqual(name, data["type"])   # the JSON type agrees with the event line
                    events.append((data["type"], data))
                    if data["type"] in until or (stop_after and data["type"] == stop_after):
                        break
        finally:
            c.close()
        return events, keepalives

    def status(self, run):
        st, b = self.call("GET", P + f"runs/{run}")
        self.assertEqual(200, st)
        return b

    def stats(self):
        return self.call("GET", "/_stats", key=None)[1]

    def scenario(self, name):
        self.assertEqual(200, self.call("POST", f"/_scenario?name={name}", key=None)[0])

    # ---- the gateway and the fixed check ----

    # The shapes are the API-server docs' (final fix wave): /v1/capabilities has the run features and no «runs» key; /v1/toolsets
    # is the real v0.23.5 list object {object: list, platform, data: [{name, label, description, enabled, configured, tools}]}.
    DOCS_FEATURES = ("run_submission", "run_status", "run_events_sse", "run_stop")

    def test_health_toolsets_capabilities(self):
        st, b = self.call("GET", "/health", key=None)   # unauthenticated liveness probe (the docs)
        self.assertEqual((200, {"status": "ok"}), (st, b))
        st, b = self.call("GET", P + "toolsets")
        self.assertEqual(200, st)
        self.assertEqual(("list", "api_server"), (b["object"], b["platform"]))
        b = b["data"]
        for s in b:
            self.assertEqual({"name", "label", "description", "enabled", "configured", "tools"}, set(s))
        self.assertEqual(["web_search", "web_extract"], [t for s in b if s["enabled"] for t in s["tools"]])
        self.assertIn("terminal", [t for s in b if not s["enabled"] for t in s["tools"]])   # a disabled set: her client skips it
        st, b = self.call("GET", P + "capabilities")
        self.assertEqual(200, st)
        self.assertEqual("hermes.api_server.capabilities", b["object"])
        self.assertEqual({"type": "bearer", "required": True}, b["auth"])
        self.assertNotIn("runs", b["features"])
        for f in self.DOCS_FEATURES + ("run_unknown_resolution",):
            self.assertIs(True, b["features"][f], f)
        self.assertEqual(200, self.call("GET", "/p/sahar-research-local/v1/toolsets")[0])

    def test_bad_key_is_401_and_unknown_profile_404(self):
        self.assertEqual(401, self.call("GET", P + "toolsets", key="wrong")[0])
        self.assertEqual(401, self.call("GET", P + "toolsets", key=None)[0])
        self.assertEqual(404, self.call("GET", "/p/other/v1/toolsets")[0])
        self.assertEqual(404, self.call("GET", P + "runs/run-9999")[0])
        self.assertEqual(2, self.stats()["unauthorized"])

    def test_extra_tool_profile(self):
        self.scenario("extra-tool")
        st, b = self.call("GET", P + "toolsets")
        self.assertIn("terminal", [t for s in b["data"] if s["enabled"] for t in s["tools"]])

    # ---- ok ----

    def test_ok_run_steps_then_a_valid_report_on_its_page(self):
        run = self.start()
        events, _ = self.stream(run)
        self.assertEqual(["tool.started", "tool.completed", "tool.started", "tool.completed", "run.completed"], [t for t, _ in events])
        self.assertEqual("web_search", events[0][1]["tool"])
        self.assertIsInstance(events[0][1]["preview"], str)   # the docs: tool.started carries «tool» and «preview»
        self.assertNotIn("args", events[0][1])
        self.assertNotEqual(events[0][1]["preview"], events[2][1]["preview"])
        s = self.status(run)
        self.assertEqual(("completed", "sahar-aaaaaaaaaaaa", []), (s["status"], s["session_id"], s["pending_controls"]))
        report = json.loads(s["output"])
        self.assertEqual(["A", "B", "C"], [o["id"] for o in report["options"]])
        self.assertEqual("A", report["recommendation"]["option"])
        page = self.call("GET", "/usb-mics", key=None, port=self.page_port)[1].decode("utf-8")
        for o in report["options"]:
            src = o["sources"][0]
            self.assertEqual(f"https://mic-reviews.example.com:{self.page_port}/usb-mics", src["url"])
            self.assertGreaterEqual(len(src["quote"].split()), 6)
            self.assertLessEqual(len(src["quote"]), 300)
        self.assertIn(fh.QUOTE_A, page)
        self.assertIn(fh.QUOTE_B, page)
        self.assertNotIn(fh.QUOTE_C, page)   # option C stays unverified by design
        self.assertEqual(404, self.call("GET", "/other", key=None, port=self.page_port)[0])

    def test_idempotency_key_same_run_and_conflict(self):
        run = self.start(key="sahar-bbbbbbbbbbbb-1")
        self.assertEqual(run, self.start(key="sahar-bbbbbbbbbbbb-1"))
        st, b = self.call("POST", P + "runs", {"input": "another", "instructions": "x"}, headers={"Idempotency-Key": "sahar-bbbbbbbbbbbb-1"})
        self.assertEqual(409, st)
        self.assertEqual("idempotency_key_conflict", b["error"]["code"])
        self.assertNotEqual(run, self.start(key="sahar-bbbbbbbbbbbb-2"))
        self.assertEqual(["sahar-bbbbbbbbbbbb-1", "sahar-bbbbbbbbbbbb-2"], [r["key"] for r in self.stats()["runs"]])

    def test_hold_keeps_it_running_and_a_new_stream_resumes_where_it_was(self):
        self.call("POST", "/_hold?on=1", key=None)
        run = self.start()
        events, keepalives = self.stream(run, max_s=4, stop_after="keepalive")
        self.assertEqual(4, len(events))   # both steps, then it waits
        self.assertGreaterEqual(keepalives, 1)
        self.assertEqual("running", self.status(run)["status"])
        self.call("POST", "/_hold?on=0", key=None)
        events, _ = self.stream(run)
        self.assertEqual(["run.completed"], [t for t, _ in events])   # a stream again (her restart): no step is sent twice
        self.assertEqual("completed", self.status(run)["status"])
        r = self.stats()["runs"][0]
        self.assertEqual((2, 4), (r["streams"], r["delivered"]))

    def test_stop_ends_the_stream_and_is_timed(self):
        self.call("POST", "/_hold?on=1", key=None)
        run = self.start()
        result = {}
        t = threading.Thread(target=lambda: result.update(ev=self.stream(run, max_s=10)))
        t.start()
        time.sleep(1.8)
        before = int(time.time() * 1000)
        self.assertEqual(200, self.call("POST", P + f"runs/{run}/stop", b"")[0])
        t.join(5)
        self.assertEqual("run.interrupted", result["ev"][0][-1][0])
        self.assertEqual("cancelled", self.status(run)["status"])
        stops = self.stats()["runs"][0]["stops"]
        self.assertEqual(1, len(stops))
        self.assertGreaterEqual(stops[0], before)

    # ---- the other scenarios ----

    def test_loop_five_identical_starts_until_stopped(self):
        self.scenario("loop")
        run = self.start()
        events, keepalives = self.stream(run, max_s=5, stop_after="keepalive")
        self.assertEqual(5, len(events))
        self.assertTrue(all(t == "tool.started" and d["tool"] == "web_search" and d["preview"] == "same" for t, d in events))
        self.assertEqual("running", self.status(run)["status"])   # it never ends by itself
        self.call("POST", P + f"runs/{run}/stop", b"")
        self.assertEqual("cancelled", self.status(run)["status"])

    def test_quota_is_429_with_a_rate_word(self):
        self.scenario("quota")
        st, b = self.call("POST", P + "runs", {"input": "q", "instructions": "x"}, headers={"Idempotency-Key": "sahar-cccccccccccc-1"})
        self.assertEqual(429, st)
        self.assertIn("rate limit", b["error"]["message"])
        self.assertEqual([], self.stats()["runs"])

    def unknown_run(self, key="sahar-dddddddddddd-1", session="sahar-dddddddddddd"):
        """Attempt 1 of the «unknown» scenario: two steps, then the client goes away (a restart) and its status turns unknown."""
        self.scenario("unknown")
        run = self.start(key=key, session=session)
        events, _ = self.stream(run, max_s=3, stop_after="keepalive")
        self.assertEqual(["tool.started", "tool.completed"], [t for t, _ in events])
        deadline = time.time() + 5
        while time.time() < deadline and self.status(run)["status"] != "unknown":
            time.sleep(0.2)
        return run

    def test_unknown_first_attempt_hangs_then_is_unknown_after_a_drop(self):
        run = self.unknown_run()
        s = self.status(run)
        self.assertEqual("unknown", s["status"])
        self.assertIsInstance(s["admission_id"], str)          # the identity resolve-unknown echoes (the docs)
        self.assertIsInstance(s["execution_generation"], int)
        st, b = self.call("POST", P + f"runs/{run}/stop", b"")
        self.assertEqual((409, "unknown_execution"), (st, b["error"]["code"]))   # plain stop is refused for an unknown run
        again = self.start(key="sahar-dddddddddddd-2", session="sahar-dddddddddddd-2")   # a NEW session is never blocked
        events, _ = self.stream(again)
        self.assertEqual("run.completed", events[-1][0])
        self.assertEqual("completed", self.status(again)["status"])

    def test_unknown_blocks_its_session_until_resolved(self):
        run = self.unknown_run()
        s = self.status(run)
        again = self.start(key="sahar-dddddddddddd-2", session="sahar-dddddddddddd")   # the same session: it waits behind the unknown turn
        events, keepalives = self.stream(again, max_s=2)
        self.assertEqual([], events)
        self.assertGreaterEqual(keepalives, 1)
        path = P + f"runs/{run}/resolve-unknown"
        ident = {"admission_id": s["admission_id"], "execution_generation": s["execution_generation"]}
        st, b = self.call("POST", path, {**ident, "extra": 1})
        self.assertEqual((400, "invalid_params"), (st, b["error"]["code"]))   # exactly the two fields
        st, b = self.call("POST", path, {**ident, "execution_generation": ident["execution_generation"] + 1})
        self.assertEqual((409, "stale_generation"), (st, b["error"]["code"]))
        st, b = self.call("POST", path, {**ident, "admission_id": "adm_other"})
        self.assertEqual((409, "not_found"), (st, b["error"]["code"]))
        st, b = self.call("POST", path, ident)
        self.assertEqual((200, {"outcome": "interrupted", "run_id": run}), (st, b))
        self.assertEqual((200, {"outcome": "interrupted", "run_id": run}), self.call("POST", path, ident))   # an exact repeat: the same receipt
        self.assertEqual("interrupted", self.status(run)["status"])
        events, _ = self.stream(again)
        self.assertEqual("run.completed", events[-1][0])
        self.assertEqual([True, False], [r["resolved"] for r in self.stats()["runs"]])

    def test_resolve_unknown_on_a_run_that_is_not_unknown_is_stale(self):
        run = self.start()
        self.stream(run)
        st, b = self.call("POST", P + f"runs/{run}/resolve-unknown", {"admission_id": "adm_run-0001", "execution_generation": 1})
        self.assertEqual((409, "stale_generation"), (st, b["error"]["code"]))

    def test_approval_waits_and_a_deny_fails_it(self):
        self.scenario("approval")
        run = self.start()
        events, _ = self.stream(run, max_s=5, stop_after="approval.request")
        self.assertEqual(["tool.started", "approval.request"], [t for t, _ in events])
        s = self.status(run)
        self.assertEqual("waiting_for_approval", s["status"])
        self.assertEqual([{"prompt_id": "prompt-1", "execution_generation": 1}], s["pending_controls"])
        self.assertEqual(409, self.call("POST", P + f"runs/{run}/approval", {"request_id": "prompt-1", "execution_generation": 2, "choice": "deny"})[0])
        self.assertEqual(200, self.call("POST", P + f"runs/{run}/approval", {"request_id": "prompt-1", "execution_generation": 1, "choice": "deny"})[0])
        s = self.status(run)
        self.assertEqual(("failed", []), (s["status"], s["pending_controls"]))
        self.assertEqual(1, self.stats()["denied"])

    def test_a_scenario_switch_does_not_change_a_run_already_going(self):
        self.call("POST", "/_hold?on=1", key=None)
        run = self.start()
        self.scenario("quota")
        self.call("POST", "/_hold?on=0", key=None)
        events, _ = self.stream(run)
        self.assertEqual("run.completed", events[-1][0])
        self.assertEqual(400, self.call("POST", "/_scenario?name=nope", key=None)[0])

    # ---- 2د: a section of the research department ----

    def test_section_returns_a_team_section_on_its_page_and_keeps_the_instructions_first_line_only(self):
        self.scenario("section")
        st, b = self.call("POST", P + "runs", {"input": "SENTINELQ سؤال", "instructions": "إنت واحد من فريق البحث. سطر\nالقواعد: SECRETRULE",
                                                "session_id": "sahar-cccccccccccc"}, headers={"Idempotency-Key": "sahar-cccccccccccc-1"})
        self.assertEqual(202, st, b)
        events, _ = self.stream(b["run_id"])
        self.assertEqual("run.completed", events[-1][0])
        section = json.loads(self.status(b["run_id"])["output"])
        self.assertEqual({"title", "paragraphs", "gaps"}, set(section))
        claims = [c for p in section["paragraphs"] for c in p["claims"]]
        page = self.call("GET", "/usb-mics", key=None, port=self.page_port)[1].decode("utf-8")
        self.assertEqual(2, len(claims))
        for c in claims:
            self.assertEqual(f"https://mic-reviews.example.com:{self.page_port}/usb-mics", c["url"])
            self.assertIn(c["quote"], page)   # both verify: the report has numbered sources
        run = self.stats()["runs"][0]
        self.assertEqual("إنت واحد من فريق البحث. سطر", run["instr"])
        self.assertNotIn("SECRETRULE", json.dumps(self.stats(), ensure_ascii=False))

    def test_stats_never_hold_an_input_or_the_key(self):
        run = self.start(text="SENTINELQ ابحثيلي عن مايك")
        self.stream(run)
        raw = json.dumps(self.stats(), ensure_ascii=False)
        self.assertNotIn("SENTINELQ", raw)
        self.assertNotIn(KEY, raw)
        self.assertNotIn("SquirrelMic", raw)


if __name__ == "__main__":
    unittest.main()
