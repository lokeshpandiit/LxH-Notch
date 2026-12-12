"""Authenticated localhost bridge from LxH Notch to the original Tk Study engine.

Only whitelisted existing Study Mode callbacks can be invoked. All GUI work is
scheduled onto Tk's main thread with app.after; timer/blocker logic is not copied.
"""
import atexit
import hmac
import json
import os
import secrets
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


class _StudyBridgeServer(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

    def __init__(self, address, handler, *, token, app, actions, logger, status_provider=None):
        super().__init__(address, handler)
        self.token = token
        self.app = app
        self.actions = dict(actions)
        self.logger = logger
        self.status_provider = status_provider


class _StudyBridgeHandler(BaseHTTPRequestHandler):
    server: _StudyBridgeServer

    def log_message(self, fmt, *args):
        # Avoid noisy console output from the pythonw background process.
        return

    def _reply(self, status, payload):
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path != "/status":
            self._reply(404, {"ok": False, "error": "not_found"})
            return

        if self.client_address[0] not in ("127.0.0.1", "::1"):
            self._reply(403, {"ok": False, "error": "loopback_only"})
            return

        supplied = self.headers.get("X-LxH-Token", "")
        if not hmac.compare_digest(str(supplied), self.server.token):
            self._reply(403, {"ok": False, "error": "unauthorized"})
            return

        provider = self.server.status_provider
        if provider is None:
            self._reply(503, {"ok": False, "error": "status_unavailable"})
            return

        try:
            self._reply(200, {"ok": True, "status": provider()})
        except Exception as exc:
            try:
                self.server.logger("NOTCH BRIDGE STATUS ERROR: " + repr(exc))
            except Exception:
                pass
            self._reply(503, {"ok": False, "error": "status_unavailable"})

    def do_POST(self):
        if self.path != "/command":
            self._reply(404, {"ok": False, "error": "not_found"})
            return

        if self.client_address[0] not in ("127.0.0.1", "::1"):
            self._reply(403, {"ok": False, "error": "loopback_only"})
            return

        try:
            length = int(self.headers.get("Content-Length", "0"))
            if length < 1 or length > 4096:
                self._reply(413, {"ok": False, "error": "invalid_body_size"})
                return
            raw = self.rfile.read(length)
            request = json.loads(raw.decode("utf-8"))
            supplied = str(request.get("token", ""))
            action_name = str(request.get("action", ""))
        except Exception:
            self._reply(400, {"ok": False, "error": "invalid_request"})
            return

        if not hmac.compare_digest(supplied, self.server.token):
            self._reply(403, {"ok": False, "error": "unauthorized"})
            return

        callback = self.server.actions.get(action_name)
        if callback is None:
            self._reply(404, {"ok": False, "error": "unknown_action"})
            return

        def invoke():
            try:
                callback()
            except Exception as exc:
                try:
                    self.server.logger("NOTCH BRIDGE ACTION ERROR [" + action_name + "]: " + repr(exc))
                except Exception:
                    pass

        try:
            self.server.app.after(0, invoke)
            self._reply(202, {"ok": True, "accepted": action_name})
        except Exception as exc:
            try:
                self.server.logger("NOTCH BRIDGE DISPATCH ERROR: " + repr(exc))
            except Exception:
                pass
            self._reply(503, {"ok": False, "error": "study_ui_unavailable"})


def start_study_control_bridge(app, actions, logger, status_provider=None):
    """Start a private loopback HTTP listener and atomically publish its token."""
    base_dir = os.path.dirname(os.path.abspath(__file__))
    metadata_path = os.path.join(base_dir, "notch_control_bridge.json")
    token = secrets.token_urlsafe(32)
    server = _StudyBridgeServer(
        ("127.0.0.1", 0),
        _StudyBridgeHandler,
        token=token,
        app=app,
        actions=actions,
        logger=logger,
        status_provider=status_provider,
    )
    port = int(server.server_address[1])

    metadata = {
        "version": 1,
        "host": "127.0.0.1",
        "port": port,
        "token": token,
        "process_id": os.getpid(),
    }
    temporary_path = metadata_path + ".tmp"
    with open(temporary_path, "w", encoding="utf-8") as stream:
        json.dump(metadata, stream)
    os.replace(temporary_path, metadata_path)

    thread = threading.Thread(
        target=server.serve_forever,
        name="LxH-Notch-Study-Bridge",
        daemon=True,
    )
    thread.start()

    def cleanup():
        try:
            server.shutdown()
            server.server_close()
        except Exception:
            pass
        try:
            with open(metadata_path, "r", encoding="utf-8") as stream:
                current = json.load(stream)
            if current.get("token") == token:
                os.remove(metadata_path)
        except Exception:
            pass

    atexit.register(cleanup)
    try:
        logger("NOTCH CONTROL BRIDGE READY on 127.0.0.1:" + str(port))
    except Exception:
        pass
    return server
