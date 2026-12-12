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
        self.metadata_path = None
        self.ready_event = threading.Event()
        self.thread = None
        self._cleanup_lock = threading.Lock()
        self._cleaned = False

    def service_actions(self):
        self.ready_event.set()

    def cleanup(self):
        with self._cleanup_lock:
            if self._cleaned:
                return
            self._cleaned = True

        try:
            self.shutdown()
        except Exception:
            pass
        try:
            self.server_close()
        except Exception:
            pass

        metadata_path = self.metadata_path
        if not metadata_path:
            return
        try:
            with open(metadata_path, "r", encoding="utf-8") as stream:
                current = json.load(stream)
            if isinstance(current, dict) and hmac.compare_digest(
                str(current.get("token", "")), self.token
            ):
                os.remove(metadata_path)
        except FileNotFoundError:
            pass
        except Exception as exc:
            try:
                self.logger("NOTCH BRIDGE CLEANUP ERROR: " + repr(exc))
            except Exception:
                pass


class _StudyBridgeHandler(BaseHTTPRequestHandler):
    server: _StudyBridgeServer

    def log_message(self, fmt, *args):
        return

    def _reply(self, status, payload):
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        try:
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.end_headers()
            self.wfile.write(body)
        except (BrokenPipeError, ConnectionResetError, OSError):
            return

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
            status = provider()
            if not isinstance(status, dict):
                raise TypeError("The Study status provider must return a dictionary.")
            self._reply(200, {"ok": True, "status": status})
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
            if not isinstance(request, dict):
                raise ValueError("Request body must be a JSON object.")
            supplied = request.get("token", "")
            action_name = request.get("action", "")
            if not isinstance(supplied, str) or not isinstance(action_name, str):
                raise ValueError("Token and action must be strings.")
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
                    self.server.logger(
                        "NOTCH BRIDGE ACTION ERROR [" + action_name + "]: " + repr(exc)
                    )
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
    server.metadata_path = metadata_path

    thread = threading.Thread(
        target=server.serve_forever,
        kwargs={"poll_interval": 0.1},
        name="LxH-Notch-Study-Bridge",
        daemon=True,
    )
    server.thread = thread
    thread.start()

    if not server.ready_event.wait(timeout=2.0):
        server.cleanup()
        raise RuntimeError("The private Study bridge listener did not become ready.")

    metadata = {
        "version": 1,
        "host": "127.0.0.1",
        "port": int(server.server_address[1]),
        "token": token,
        "process_id": os.getpid(),
    }
    temporary_path = metadata_path + "." + token + ".tmp"
    try:
        with open(temporary_path, "x", encoding="utf-8") as stream:
            json.dump(metadata, stream)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temporary_path, metadata_path)
    except Exception:
        try:
            os.remove(temporary_path)
        except OSError:
            pass
        server.cleanup()
        raise

    atexit.register(server.cleanup)
    try:
        logger("NOTCH CONTROL BRIDGE READY on 127.0.0.1:" + str(metadata["port"]))
    except Exception:
        pass
    return server
