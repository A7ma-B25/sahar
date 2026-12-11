"""A fake Hermes Agent gateway for the 'jarvis' stage (0.27 «جارفيس»): 127.0.0.1 only, never the internet.

It speaks the Runs API in the shapes of Hermes' own API-server docs (hermes-agent.nousresearch.com, «API Server»; final fix wave:
the fake once mirrored our client's guesses, now the docs win), and serves the page its report cites.

Hermes (http://127.0.0.1:<port>; every /p/... request needs "Authorization: Bearer <key>", else 401):
  GET  /health                               {"status":"ok"} (unauthenticated liveness probe)
  GET  /p/<profile>/v1/toolsets              {"object":"list","platform":"api_server","data":[{"name","label","description","enabled",
                                             "configured","tools":[...]}, ...]} (real v0.23.5 shape): «web» enabled
                                             (web_search, web_extract); «terminal» disabled (enabled in extra-tool)
  GET  /p/<profile>/v1/capabilities          {"object":"hermes.api_server.capabilities",...,"features":{"run_submission":true,
                                             "run_status":true,"run_events_sse":true,"run_stop":true,...}} (no «runs» key)
  POST /p/<profile>/v1/runs                  202 {"run_id","status":"started"}; Idempotency-Key: the same key and body = the same
                                             run, another body = 409 idempotency_key_conflict
  GET  /p/<profile>/v1/runs/<id>             {"object":"hermes.run","run_id","status","output","session_id","pending_controls":[...]}
  GET  /p/<profile>/v1/runs/<id>/events      SSE: "event: <type>" + "data: {json}" per event, ": keepalive" while it waits;
                                             tool.started carries «tool» and «preview» (an argument preview), never «args»
  POST /p/<profile>/v1/runs/<id>/stop        the run is cancelled (its stream ends); 409 unknown_execution for an unknown run
  POST /p/<profile>/v1/runs/<id>/resolve-unknown  {"admission_id","execution_generation"} exactly (else 400 invalid_params):
                                             an unknown run becomes interrupted and its session's waiting turns go on;
                                             200 {"outcome":"interrupted","run_id"} (the same receipt again on an exact repeat);
                                             409 stale_generation (not unknown / another generation), 409 not_found (another admission)
  POST /p/<profile>/v1/runs/<id>/approval    {"request_id","execution_generation","choice"}: a deny clears the control
  Profiles: sahar-research and sahar-research-local; any other is 404 (missing-profile).
The page (https://<page-host>:<page-port>/usb-mics with --cert/--key; plain http without them, for the unit tests): the stage
maps <page-host> to 127.0.0.1 with SAHAR_TEST_RESOLVE (test mode only). Options A and B quote it word for word; option C's
quote is not on it (her card shows it «✖», so the option stays «⚠»).
Control (no key; for the stage and the tests):
  GET  /_stats                  {"scenario","hold","runs":[...],"counts":{...},"denied":n,"unauthorized":n}
  POST /_scenario?name=<s>      switch the scenario (FAKE_HERMES sets the first one)
  POST /_hold?on=1|0            while on, an ok run keeps its stream open after its steps and does not complete
Scenarios (env FAKE_HERMES=ok|loop|quota|unknown|extra-tool|approval|section, default ok):
  ok          two tool steps, then a valid report (spec §5.3)
  section     2د: as ok, but the output is one research-department section (TeamSection's JSON): two claims quoting the
              page word for word (both verify); every run's instructions' first line is kept («instr» in /_stats)
  loop        the same web_search call, 5 times in a row (her 5th identical start must stop the run)
  quota       POST runs is 429 (today's free quota is spent)
  unknown     attempt 1 (Idempotency-Key ending «-1») never ends; once its stream drops (she restarted) its status is «unknown»
              (with its admission_id and execution_generation); as the docs say, a later run in the SAME session waits (only
              keepalives) until resolve-unknown; a later attempt in another session, or after the resolve, runs as ok.
              capabilities advertise run_unknown_resolution.
  extra-tool  the profile also has «terminal» (her fixed check refuses before any run)
  approval    the run asks an approval (approval.request; status waiting_for_approval) and waits; a deny ends it
Nothing is written to disk. A run keeps its input only to compare an Idempotency-Key's body; /_stats never returns a body,
an input or a key — ids, keys' job parts, counts, times (ms since the epoch) and the instructions' first line (fixed in her code) only.
"""
import argparse
import json
import os
import ssl
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

SCENARIOS = ("ok", "loop", "quota", "unknown", "extra-tool", "approval", "section")
PROFILES = ("sahar-research", "sahar-research-local")
STEP_GAP = 0.3       # seconds between two events
KEEPALIVE = 0.5      # seconds between keepalives while a run waits

LOCK = threading.Lock()
STATE = {"scenario": "ok", "hold": False}
RUNS = {}            # run id -> run (dict)
BY_KEY = {}          # Idempotency-Key -> run id
COUNTS = {}
TALLY = {"unauthorized": 0, "denied": 0, "conflicts": 0}
CONFIG = {"key": "", "page_host": "mic-reviews.example.com", "page_port": 0}
CHANGED = threading.Condition(LOCK)


def now_ms():
    return int(time.time() * 1000)


def count(route):
    with LOCK:
        COUNTS[route] = COUNTS.get(route, 0) + 1


def capabilities():
    """GET /v1/capabilities in the docs' shape (no «runs» key)."""
    return {"object": "hermes.api_server.capabilities", "platform": "hermes-agent", "model": "hermes-agent",
            "auth": {"type": "bearer", "required": True},
            "features": {"chat_completions": True, "responses_api": True, "run_submission": True, "run_status": True,
                         "run_events_sse": True, "run_stop": True, "reasoning_streaming": True, "run_unknown_resolution": True}}


def page_url():
    return f"https://{CONFIG['page_host']}:{CONFIG['page_port']}/usb-mics"


# The cited page. Each option's quote is a sentence of it (A in English, B in Arabic); option C's quote is not on it.
QUOTE_A = "The SquirrelMic A1 gives clear cardioid sound for streaming and costs 79 dollars"
QUOTE_B = "ميكروفون سنجاب بي تو بيعطي صوت نضيف وواضح للبودكاست وسعره 95 دولار"
QUOTE_C = "The SquirrelMic C3 won every studio award this year without exception"
PAGE = (
    "<!doctype html><html><head><meta charset=\"utf-8\"><title>USB mics</title>"
    "<script>var tracking = 1;</script></head><body>"
    f"<h1>Best USB microphones</h1><p>{QUOTE_A}.</p><p>{QUOTE_B}.</p>"
    "<p>The SquirrelMic C3 is new this year.</p></body></html>"
)


def report():
    """A valid report (spec §5.3): 3 options, the recommendation names A."""
    src = lambda q: [{"url": page_url(), "quote": q}]  # noqa: E731
    return json.dumps({
        "options": [
            {"id": "A", "title": "ميكسنجاب A1", "summary": "صوت واضح وسعر منيح", "pros": ["نضيف"], "cons": ["بلا ذراع"], "sources": src(QUOTE_A)},
            {"id": "B", "title": "ميكسنجاب B2", "summary": "للبودكاست", "pros": ["واضح"], "cons": ["أغلى شوي"], "sources": src(QUOTE_B)},
            {"id": "C", "title": "ميكسنجاب C3", "summary": "جديد", "pros": ["جوائز"], "cons": ["ما في تجارب"], "sources": src(QUOTE_C)},
        ],
        "recommendation": {"option": "A", "why": "أرخص وواضح"},
        "gaps": ["ما جربنا الصوت بإيدنا"],
    }, ensure_ascii=False)


def section():
    """2د: one staff member's section (TeamSection.Instructions' shape): two claims, each quoting the page word for word."""
    claim = lambda text, q: {"text": text, "url": page_url(), "quote": q}  # noqa: E731
    return json.dumps({
        "title": "مايكات للبث",
        "paragraphs": [{"claims": [claim("المايك الأول صوتو واضح وسعرو منيح", QUOTE_A), claim("التاني نضيف للبودكاست", QUOTE_B)]}],
        "gaps": [],
    }, ensure_ascii=False)


def done(tool):
    """tool.completed as the docs list it: tool, duration (s), error, and a short result preview."""
    return {"tool": tool, "duration": 0.3, "error": False, "preview": "ok"}


def new_run(profile, key, session, body, instr=""):
    """The run's script is fixed when it starts (a later /_scenario does not change a run already going)."""
    scenario = STATE["scenario"]
    if scenario == "unknown" and not key.endswith("-1"):
        scenario = "ok"
    if scenario == "loop":
        events = [("tool.started", {"tool": "web_search", "preview": "same"}) for _ in range(5)]
    elif scenario == "approval":
        events = [("tool.started", {"tool": "web_search", "preview": "a"}),
                  ("approval.request", {"prompt_id": "prompt-1", "execution_generation": 1})]
    elif scenario == "unknown":
        events = [("tool.started", {"tool": "web_search", "preview": "a"}), ("tool.completed", done("web_search"))]
    else:
        events = [("tool.started", {"tool": "web_search", "preview": "a"}), ("tool.completed", done("web_search")),
                  ("tool.started", {"tool": "web_extract", "preview": "page"}), ("tool.completed", done("web_extract"))]
    rid = "run-%04d" % (len(RUNS) + 1)
    run = {
        "id": rid, "profile": profile, "key": key, "session": session, "body": body, "scenario": scenario,
        "status": "running", "events": events, "delivered": 0, "started": now_ms(), "stops": [], "streams": 0,
        "dropped": False, "pending": [], "denied": [], "output": None,
        "admission": "adm_" + rid, "generation": 1, "resolved": False, "instr": instr,
    }
    RUNS[rid] = run
    BY_KEY[key] = rid
    return run


def blocked(run):
    """The docs: an unknown turn holds its session — a later run there waits until it is resolved."""
    return run["session"] is not None and any(
        o is not run and o["session"] == run["session"] and o["started"] <= run["started"] and status_of(o) == "unknown"
        for o in RUNS.values())


def public(run):
    """What /_stats tells about a run: ids, the key (sahar-<job>-<attempt>[-tag]), the session, counts, times. Never the input."""
    return {k: run[k] for k in ("id", "profile", "key", "session", "scenario", "status", "delivered", "started", "stops", "streams", "dropped",
                                "denied", "resolved", "instr")}


def status_of(run):
    if run["scenario"] == "unknown" and run["dropped"] and run["status"] == "running" and not run["resolved"]:
        return "unknown"
    if run["status"] == "running" and run["pending"]:
        return "waiting_for_approval"
    return run["status"]


class Hermes(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *a):  # quiet: no request lines
        pass

    def _send(self, code, obj=None, headers=None):
        body = b"" if obj is None else json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)

    def _body(self):
        n = int(self.headers.get("Content-Length") or 0)
        return self.rfile.read(n) if n else b""

    def _authorized(self):
        if self.headers.get("Authorization", "") == "Bearer " + CONFIG["key"]:
            return True
        with LOCK:
            TALLY["unauthorized"] += 1
        self._send(401, {"error": {"message": "unauthorized"}})
        return False

    def _route(self):
        """(profile, rest) for /p/<profile>/v1/<rest>, else None."""
        parts = urlparse(self.path).path.strip("/").split("/")
        if len(parts) >= 3 and parts[0] == "p" and parts[2] == "v1":
            return parts[1], parts[3:]
        return None

    # ---- GET ----

    def do_GET(self):
        u = urlparse(self.path)
        if u.path == "/_stats":
            with LOCK:
                return self._send(200, {"scenario": STATE["scenario"], "hold": STATE["hold"], "runs": [public(r) for r in RUNS.values()],
                                        "counts": dict(COUNTS), **TALLY})
        if u.path in ("/health", "/v1/health"):
            count("health")
            return self._send(200, {"status": "ok"})
        r = self._route()
        if r is None:
            return self._send(404, {"error": "not found"})
        profile, rest = r
        count("GET " + "/".join(x if not x.startswith("run-") else "<id>" for x in rest))
        if not self._authorized():
            return
        if profile not in PROFILES:
            return self._send(404, {"error": "no such profile"})
        if rest == ["toolsets"]:
            return self._send(200, {"object": "list", "platform": "api_server", "data": [
                {"name": "web", "label": "Web", "description": "Search and read web pages", "enabled": True, "configured": True,
                 "tools": ["web_search", "web_extract"]},
                {"name": "terminal", "label": "Terminal", "description": "Run shell commands",
                 "enabled": STATE["scenario"] == "extra-tool", "configured": True, "tools": ["terminal"]},
            ]})
        if rest == ["capabilities"]:
            return self._send(200, capabilities())
        if len(rest) >= 2 and rest[0] == "runs":
            with LOCK:
                run = RUNS.get(rest[1])
            if run is None or run["profile"] != profile:
                return self._send(404, {"error": "no such run"})
            if len(rest) == 2:
                with LOCK:
                    st = status_of(run)
                    body = {"object": "hermes.run", "run_id": run["id"], "status": st,
                            "output": run["output"] if st == "completed" else None,
                            "session_id": run["session"],
                            "pending_controls": [dict(p) for p in run["pending"]]}
                    if st == "unknown":
                        body.update(admission_id=run["admission"], execution_generation=run["generation"])
                    return self._send(200, body)
            if len(rest) == 3 and rest[2] == "events":
                return self._events(run)
        self._send(404, {"error": "not found"})

    def _events(self, run):
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.send_header("Cache-Control", "no-cache")
        self.send_header("Connection", "close")
        self.end_headers()
        self.close_connection = True
        with LOCK:
            run["streams"] += 1
        try:
            while True:
                with LOCK:
                    status = run["status"]
                    held = status == "running" and blocked(run)   # waits behind an unknown turn in its session
                    pending = not held and run["delivered"] < len(run["events"])
                    ev = run["events"][run["delivered"]] if pending else None
                    if pending:
                        run["delivered"] += 1
                        if ev[0].startswith("approval"):
                            run["pending"] = [{"prompt_id": ev[1]["prompt_id"], "execution_generation": ev[1]["execution_generation"]}]
                    finish = (not held and not pending and status == "running" and run["scenario"] in ("ok", "section") and not STATE["hold"])
                    if finish:
                        run["status"] = "completed"
                        run["output"] = section() if run["scenario"] == "section" else report()
                if status != "running":   # ended meanwhile (another stream completed it, a stop, a deny)
                    end = "run.completed" if status == "completed" else "run.interrupted"
                    self._write(f"event: {end}\ndata: {{\"type\": \"{end}\"}}\n\n")
                    return
                if ev is not None:
                    self._write(f"event: {ev[0]}\ndata: {json.dumps({'type': ev[0], **ev[1]}, ensure_ascii=False)}\n\n")
                    time.sleep(STEP_GAP)
                    continue
                if finish:
                    self._write("event: run.completed\ndata: {\"type\": \"run.completed\"}\n\n")
                    return
                self._write(": keepalive\n\n")
                with CHANGED:
                    CHANGED.wait(KEEPALIVE)
        except OSError:
            with LOCK:
                run["dropped"] = True   # she went away mid-stream (a restart): «unknown» for that scenario

    def _write(self, text):
        self.wfile.write(text.encode("utf-8"))
        self.wfile.flush()

    # ---- POST ----

    def do_POST(self):
        u = urlparse(self.path)
        body = self._body()
        q = parse_qs(u.query)
        if u.path == "/_scenario":
            name = q.get("name", [""])[0]
            if name not in SCENARIOS:
                return self._send(400, {"error": "unknown scenario"})
            with CHANGED:
                STATE["scenario"] = name
                CHANGED.notify_all()
            return self._send(200, {"scenario": name})
        if u.path == "/_hold":
            with CHANGED:
                STATE["hold"] = q.get("on", ["0"])[0] in ("1", "true")
                CHANGED.notify_all()
            return self._send(200, {"hold": STATE["hold"]})
        r = self._route()
        if r is None:
            return self._send(404, {"error": "not found"})
        profile, rest = r
        count("POST " + "/".join(x if not x.startswith("run-") else "<id>" for x in rest))
        if not self._authorized():
            return
        if profile not in PROFILES:
            return self._send(404, {"error": "no such profile"})
        if rest == ["runs"]:
            return self._start(profile, body)
        if len(rest) == 3 and rest[0] == "runs":
            with LOCK:
                run = RUNS.get(rest[1])
            if run is None or run["profile"] != profile:
                return self._send(404, {"error": "no such run"})
            if rest[2] == "resolve-unknown":
                return self._resolve(run, body)
            if rest[2] == "stop":
                with LOCK:
                    if status_of(run) == "unknown":
                        return self._send(409, {"error": {"code": "unknown_execution"}})
                with CHANGED:
                    run["stops"].append(now_ms())
                    if run["status"] == "running":
                        run["status"] = "cancelled"
                    CHANGED.notify_all()
                return self._send(200, {"run_id": run["id"], "status": run["status"]})
            if rest[2] == "approval":
                try:
                    a = json.loads(body or b"{}")
                except ValueError:
                    return self._send(400, {"error": "bad json"})
                with CHANGED:
                    match = [p for p in run["pending"] if p["prompt_id"] == a.get("request_id")
                             and p["execution_generation"] == a.get("execution_generation")]
                    if not match:
                        return self._send(409, {"error": "no such control"})
                    run["denied"].append(a.get("choice"))
                    run["pending"] = []
                    if a.get("choice") == "deny":
                        TALLY["denied"] += 1
                        run["status"] = "failed"
                    CHANGED.notify_all()
                return self._send(200, {"ok": True})
        self._send(404, {"error": "not found"})

    def _resolve(self, run, body):
        try:
            a = json.loads(body or b"{}")
        except ValueError:
            a = None
        if not isinstance(a, dict) or set(a) != {"admission_id", "execution_generation"}:
            return self._send(400, {"error": {"code": "invalid_params"}})
        with CHANGED:
            if a["admission_id"] != run["admission"]:
                return self._send(409, {"error": {"code": "not_found"}})
            gen = a["execution_generation"]
            exact = isinstance(gen, int) and not isinstance(gen, bool) and gen == run["generation"]
            if run["resolved"] and exact:
                return self._send(200, {"outcome": "interrupted", "run_id": run["id"]})   # an exact repeat: the same receipt
            if not exact or status_of(run) != "unknown":
                return self._send(409, {"error": {"code": "stale_generation"}})
            run["resolved"] = True
            run["status"] = "interrupted"
            CHANGED.notify_all()
        return self._send(200, {"outcome": "interrupted", "run_id": run["id"]})

    def _start(self, profile, body):
        try:
            req = json.loads(body or b"{}")
        except ValueError:
            return self._send(400, {"error": "bad json"})
        if not isinstance(req, dict) or not isinstance(req.get("input"), str) or not req.get("input"):
            return self._send(400, {"error": "input required"})
        if STATE["scenario"] == "quota":
            return self._send(429, {"error": {"message": "rate limit: free quota exhausted"}})
        key = self.headers.get("Idempotency-Key", "")
        with CHANGED:
            if key and key in BY_KEY:
                old = RUNS[BY_KEY[key]]
                if old["body"] != body:
                    TALLY["conflicts"] += 1
                    return self._send(409, {"error": {"code": "idempotency_key_conflict"}})
                return self._send(200, {"run_id": old["id"], "status": status_of(old)})
            instr = req.get("instructions") if isinstance(req.get("instructions"), str) else ""
            run = new_run(profile, key or "none", req.get("session_id"), body, instr.split("\n", 1)[0])
            CHANGED.notify_all()
        self._send(202, {"run_id": run["id"], "status": "started"})


class Page(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def do_GET(self):
        count("page")
        if urlparse(self.path).path != "/usb-mics":
            self.send_response(404)
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        b = PAGE.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(b)))
        self.end_headers()
        self.wfile.write(b)


def reset(scenario="ok"):
    """Forgets every run and count (the unit tests start each case clean)."""
    with CHANGED:
        RUNS.clear()
        BY_KEY.clear()
        COUNTS.clear()
        for k in TALLY:
            TALLY[k] = 0
        STATE.update(scenario=scenario, hold=False)
        CHANGED.notify_all()


def serve(port, key, page_port, page_host, cert=None, keyfile=None, scenario=None):
    """Starts both servers (daemon threads) and returns them: (hermes, page)."""
    CONFIG.update(key=key, page_host=page_host)
    STATE["scenario"] = scenario if scenario in SCENARIOS else "ok"
    hermes = ThreadingHTTPServer(("127.0.0.1", port), Hermes)
    hermes.daemon_threads = True
    page = ThreadingHTTPServer(("127.0.0.1", page_port), Page)
    page.daemon_threads = True
    if cert:
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        ctx.load_cert_chain(cert, keyfile)
        page.socket = ctx.wrap_socket(page.socket, server_side=True)
    CONFIG["page_port"] = page.server_address[1]
    for s in (hermes, page):
        threading.Thread(target=s.serve_forever, daemon=True).start()
    return hermes, page


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=8642)
    ap.add_argument("--key", required=True)
    ap.add_argument("--page-port", type=int, default=8643)
    ap.add_argument("--page-host", default="mic-reviews.example.com")
    ap.add_argument("--cert")
    ap.add_argument("--keyfile")
    a = ap.parse_args()
    serve(a.port, a.key, a.page_port, a.page_host, a.cert, a.keyfile, os.environ.get("FAKE_HERMES", "ok"))
    while True:
        time.sleep(3600)


if __name__ == "__main__":
    main()
