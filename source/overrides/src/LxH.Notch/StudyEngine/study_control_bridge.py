"""Authenticated localhost bridge from LxH Notch to the original Tk Study engine.

Only whitelisted existing Study callbacks can be invoked. Settings reads are
redacted and settings writes are validated by the original Study process on
Tk's main thread. The bridge never handles timer/blocker logic itself.
"""
import atexit
import hmac
import json
import os
import queue
import secrets
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

# LxH_NOTCH_BRIDGE_PROTOCOL = 2
MAX_COMMAND_BYTES = 4096
MAX_SETTINGS_BYTES = 65536
MAX_SETTINGS_KEYS = 40


class _StudyBridgeServer(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

    def __init__(
        self, address, handler, *, token, app, actions, logger,
        status_provider=None, settings_provider=None, settings_updater=None
    ):
        super().__init__(address, handler)
        self.token = token
        self.app = app
        self.actions = dict(actions)
        self.logger = logger
        self.status_provider = status_provider
        self.settings_provider = settings_provider
        self.settings_updater = settings_updater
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
        try:
            body = json.dumps(payload, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        except Exception:
            status = 500
            body = b'{"ok":false,"error":"response_encoding_failed"}'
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

    def _is_loopback(self):
        return self.client_address[0] in ("127.0.0.1", "::1")

    def _is_authorized_header(self):
        supplied = self.headers.get("X-LxH-Token", "")
        return isinstance(supplied, str) and hmac.compare_digest(supplied, self.server.token)

    def _dispatch_to_tk(self, callback, timeout=3.0):
        """Run callback on Tk's main thread and return its result to this HTTP worker."""
        result_queue = queue.Queue(maxsize=1)

        def invoke():
            try:
                result_queue.put_nowait((True, callback()))
            except Exception as exc:
                try:
                    self.server.logger("NOTCH BRIDGE TK CALLBACK ERROR: " + repr(exc))
                except Exception:
                    pass
                try:
                    result_queue.put_nowait((False, str(exc)[:240]))
                except queue.Full:
                    pass

        try:
            self.server.app.after(0, invoke)
        except Exception:
            return False, "study_ui_unavailable"

        try:
            return result_queue.get(timeout=timeout)
        except queue.Empty:
            return False, "study_ui_timeout"

    def do_GET(self):
        if self.path not in ("/status", "/settings"):
            self._reply(404, {"ok": False, "error": "not_found"})
            return
        if not self._is_loopback():
            self._reply(403, {"ok": False, "error": "loopback_only"})
            return
        if not self._is_authorized_header():
            self._reply(403, {"ok": False, "error": "unauthorized"})
            return

        if self.path == "/status":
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
            return

        provider = self.server.settings_provider
        if provider is None:
            self._reply(503, {"ok": False, "error": "settings_unavailable"})
            return
        try:
            ok, settings = self._dispatch_to_tk(provider)
            if not ok:
                self._reply(503, {"ok": False, "error": "settings_unavailable", "message": str(settings)[:240]})
                return
            if not isinstance(settings, dict):
                raise TypeError("The Study settings provider must return a dictionary.")
            encoded = json.dumps(settings, ensure_ascii=False).encode("utf-8")
            if len(encoded) > MAX_SETTINGS_BYTES:
                raise ValueError("The Study settings snapshot exceeded the permitted size.")
            self._reply(200, {"ok": True, "settings": settings})
        except Exception as exc:
            try:
                self.server.logger("NOTCH BRIDGE SETTINGS READ ERROR: " + repr(exc))
            except Exception:
                pass
            self._reply(503, {"ok": False, "error": "settings_unavailable"})

    def do_POST(self):
        if self.path not in ("/command", "/settings"):
            self._reply(404, {"ok": False, "error": "not_found"})
            return
        if not self._is_loopback():
            self._reply(403, {"ok": False, "error": "loopback_only"})
            return

        maximum = MAX_SETTINGS_BYTES if self.path == "/settings" else MAX_COMMAND_BYTES
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if length < 1 or length > maximum:
                self._reply(413, {"ok": False, "error": "invalid_body_size"})
                return
            raw = self.rfile.read(length)
            request = json.loads(raw.decode("utf-8"))
            if not isinstance(request, dict):
                raise ValueError("Request body must be a JSON object.")
            supplied = request.get("token", "")
            if not isinstance(supplied, str):
                raise ValueError("Token must be a string.")
        except Exception:
            self._reply(400, {"ok": False, "error": "invalid_request"})
            return

        if not hmac.compare_digest(supplied, self.server.token):
            self._reply(403, {"ok": False, "error": "unauthorized"})
            return

        if self.path == "/settings":
            patch = request.get("settings")
            if not isinstance(patch, dict) or not patch or len(patch) > MAX_SETTINGS_KEYS:
                self._reply(400, {"ok": False, "error": "invalid_settings_patch"})
                return
            if self.server.settings_updater is None:
                self._reply(503, {"ok": False, "error": "settings_update_unavailable"})
                return

            ok, result = self._dispatch_to_tk(lambda: self.server.settings_updater(patch))
            if not ok:
                self._reply(422 if result != "study_ui_timeout" else 503,
                            {"ok": False, "error": "settings_update_rejected", "message": str(result)[:240]})
                return
            if not isinstance(result, dict):
                self._reply(500, {"ok": False, "error": "invalid_settings_result"})
                return
            encoded = json.dumps(result, ensure_ascii=False).encode("utf-8")
            if len(encoded) > MAX_SETTINGS_BYTES:
                self._reply(500, {"ok": False, "error": "settings_result_too_large"})
                return
            self._reply(200, {"ok": True, "accepted": True, "settings": result})
            return

        action_name = request.get("action", "")
        if not isinstance(action_name, str):
            self._reply(400, {"ok": False, "error": "invalid_request"})
            return
        callback = self.server.actions.get(action_name)
        if callback is None:
            self._reply(404, {"ok": False, "error": "unknown_action"})
            return

        def invoke():
            callback()

        try:
            self.server.app.after(0, invoke)
            self._reply(202, {"ok": True, "accepted": action_name})
        except Exception as exc:
            try:
                self.server.logger("NOTCH BRIDGE DISPATCH ERROR: " + repr(exc))
            except Exception:
                pass
            self._reply(503, {"ok": False, "error": "study_ui_unavailable"})


def start_study_control_bridge(
    app, actions, logger, status_provider=None,
    settings_provider=None, settings_updater=None
):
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
        settings_provider=settings_provider,
        settings_updater=settings_updater,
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
        "bridge_protocol": 2,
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
