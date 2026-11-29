"""A fake of GitHub's release downloads for the install stage, on 127.0.0.1 (CI never reaches GitHub).

  GET /A7ma-B25/sahar/releases/download/test-build/<name>  serves <root>/<name>; a setup (*.exe) answers 302 to
                                                          /assets/<name> instead: one redirect hop, as GitHub sends
                                                          release assets to its asset host
  GET /assets/<name>                                      serves <root>/<name>

A setup with a "<name>.cut-once" file beside it is cut after half its bytes once (the marker is then removed), and a
"Range: bytes=N-" request gets 206 with the rest (0.19.1: the update continues instead of starting over).

Every request is logged as "<path> -> <code> UA=<User-Agent>" (the stage checks she sends only "Sahar/<version>").
Run:  python -I tests/ui/fake_github.py --port 43210 --root DIR --log FILE
"""
import argparse
import os
import threading
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

PREFIX = "/A7ma-B25/sahar/releases/download/test-build/"


def handler(root, log):
    lock = threading.Lock()

    class H(BaseHTTPRequestHandler):
        def note(self, code):
            with lock, open(log, "a", encoding="utf-8") as f:
                f.write(f"{self.path} -> {code} UA={self.headers.get('User-Agent')}\n")

        def do_GET(self):
            path = urllib.parse.unquote(urllib.parse.urlsplit(self.path).path)
            name = None
            if path.startswith(PREFIX):
                name = path[len(PREFIX):]
                if name.endswith(".exe") and "/" not in name:
                    self.note(302)
                    self.send_response(302)
                    self.send_header("Location", "/assets/" + urllib.parse.quote(name))
                    self.send_header("Content-Length", "0")
                    self.end_headers()
                    return
            elif path.startswith("/assets/"):
                name = path[len("/assets/"):]
            file = os.path.join(root, name) if name and "/" not in name and "\\" not in name and name not in (".", "..") else None
            if not file or not os.path.isfile(file):
                self.note(404)
                self.send_error(404)
                return
            with open(file, "rb") as f:
                body = f.read()
            start = 0
            rng = self.headers.get("Range", "")
            if rng.startswith("bytes=") and rng.endswith("-") and rng[6:-1].isdigit():
                start = int(rng[6:-1])
                if start >= len(body):
                    self.note(416)
                    self.send_response(416)
                    self.send_header("Content-Length", "0")
                    self.end_headers()
                    return
            cut = os.path.isfile(file + ".cut-once")
            code = 206 if start else 200
            self.note(f"{code} range={start}" if start else code)
            self.send_response(code)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Content-Length", str(len(body) - start))
            if start:
                self.send_header("Content-Range", f"bytes {start}-{len(body) - 1}/{len(body)}")
            self.end_headers()
            if cut:
                os.remove(file + ".cut-once")
                self.wfile.write(body[start:start + (len(body) - start) // 2])
                self.wfile.flush()
                self.close_connection = True
                self.connection.shutdown(2)
                return
            self.wfile.write(body[start:])

        def log_message(self, *args):
            pass

    return H


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, required=True)
    ap.add_argument("--root", required=True)
    ap.add_argument("--log", required=True)
    a = ap.parse_args()
    ThreadingHTTPServer(("127.0.0.1", a.port), handler(os.path.abspath(a.root), a.log)).serve_forever()
