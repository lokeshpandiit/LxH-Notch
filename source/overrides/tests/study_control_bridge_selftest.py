"""Dependency-free integration tests for the LxH Study Mode localhost bridge."""
import importlib.util
import json
import os
import re
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from unittest import mock

BRIDGE_SOURCE = os.path.join(os.path.dirname(os.path.dirname(__file__)),
                             "src", "LxH.Notch", "StudyEngine", "study_control_bridge.py")
_spec = importlib.util.spec_from_file_location("lxh_study_control_bridge_tested", BRIDGE_SOURCE)
_bridge = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_bridge)


class FakeTkApp:
    def __init__(self):
        self.pending = []
        self.lock = threading.Lock()
        self.pending_event = threading.Event()

    def after(self, delay_ms, callback):
        with self.lock:
            self.pending.append(callback)
            self.pending_event.set()

    def run_pending(self):
        with self.lock:
            pending, self.pending = self.pending, []
            self.pending_event.clear()
        for callback in pending:
            callback()


class StudyBridgeIntegrationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="lxh-bridge-test-")
        self.app = FakeTkApp()
        self.calls = []
        self.logs = []
        self.file_patch = mock.patch.object(
            _bridge, "__file__", os.path.join(self.temp.name, "study_control_bridge.py"))
        self.file_patch.start()
        self.server = self.start_bridge()

    def tearDown(self):
        try:
            self.server.cleanup()
        finally:
            self.file_patch.stop()
            self.temp.cleanup()

    def start_bridge(self, status_provider=None, settings_provider=None, settings_updater=None):
        provider = status_provider or (lambda: {
            "phase": "STUDY", "remaining_seconds": 3600, "parent_break_left": 0,
            "is_break": False, "quick_study_active": False,
            "manual_pause": False, "study_day": "2026-12-12"})
        return _bridge.start_study_control_bridge(
            self.app, {"start_study": lambda: self.calls.append("start_study")},
            self.logs.append, provider,
            settings_provider=settings_provider,
            settings_updater=settings_updater)

    def url(self, server=None):
        target = server or self.server
        return "http://127.0.0.1:" + str(target.server_address[1])

    @staticmethod
    def request(url, method="GET", payload=None, headers=None):
        data = None if payload is None else (
            payload if isinstance(payload, bytes) else json.dumps(payload).encode("utf-8"))
        request = urllib.request.Request(url, data=data, headers=headers or {}, method=method)
        try:
            with urllib.request.urlopen(request, timeout=2) as response:
                return response.status, json.loads(response.read().decode("utf-8"))
        except urllib.error.HTTPError as error:
            return error.code, json.loads(error.read().decode("utf-8"))

    def metadata(self):
        path = os.path.join(self.temp.name, "notch_control_bridge.json")
        with open(path, encoding="utf-8") as stream:
            return json.load(stream)

    def test_listener_ready_and_status_requires_token(self):
        metadata = self.metadata()
        self.assertEqual(metadata["host"], "127.0.0.1")
        self.assertEqual(metadata["port"], self.server.server_address[1])
        self.assertEqual(metadata["process_id"], os.getpid())
        self.assertEqual(len(metadata["token"]), 43)
        code, body = self.request(self.url() + "/status")
        self.assertEqual(code, 403)
        self.assertEqual(body["error"], "unauthorized")
        code, body = self.request(self.url() + "/status",
                                  headers={"X-LxH-Token": metadata["token"]})
        self.assertEqual(code, 200)
        self.assertEqual(body["status"]["phase"], "STUDY")

    def test_whitelisted_command_is_queued_to_tk_thread(self):
        token = self.metadata()["token"]
        code, _ = self.request(self.url() + "/command", "POST",
                               {"token": token, "action": "not-an-action"})
        self.assertEqual(code, 404)
        code, body = self.request(self.url() + "/command", "POST",
                                  {"token": token, "action": "start_study"})
        self.assertEqual(code, 202)
        self.assertEqual(body["accepted"], "start_study")
        self.assertEqual(self.calls, [])
        self.app.run_pending()
        self.assertEqual(self.calls, ["start_study"])

    def test_malformed_and_oversized_commands_are_rejected(self):
        code, body = self.request(self.url() + "/command", "POST", b"{bad-json")
        self.assertEqual(code, 400)
        self.assertEqual(body["error"], "invalid_request")
        code, body = self.request(self.url() + "/command", "POST", b"x" * 4097)
        self.assertEqual(code, 413)
        self.assertEqual(body["error"], "invalid_body_size")

    def test_provider_error_is_not_reported_as_success(self):
        other = self.start_bridge(
            status_provider=lambda: (_ for _ in ()).throw(RuntimeError("failed")))
        try:
            code, body = self.request(
                self.url(other) + "/status",
                headers={"X-LxH-Token": self.server.token})
            self.assertEqual(code, 403)
            code, body = self.request(
                self.url(other) + "/status",
                headers={"X-LxH-Token": other.token})
            self.assertEqual(code, 503)
            self.assertEqual(body["error"], "status_unavailable")
        finally:
            other.cleanup()

    def test_old_instance_cleanup_cannot_delete_new_metadata(self):
        first_token = self.metadata()["token"]
        second = self.start_bridge()
        try:
            self.assertNotEqual(first_token, self.metadata()["token"])
            self.server.cleanup()
            self.assertEqual(self.metadata()["token"], second.token)
        finally:
            second.cleanup()
        self.assertFalse(os.path.exists(
            os.path.join(self.temp.name, "notch_control_bridge.json")))

    def tk_request(self, url, method="GET", payload=None, headers=None):
        """Make a request while servicing one queued callback on the fake Tk thread."""
        result = []
        worker = threading.Thread(
            target=lambda: result.append(self.request(url, method, payload, headers)),
            daemon=True,
        )
        worker.start()
        if not self.app.pending_event.wait(timeout=1.5):
            worker.join(timeout=0.2)
            self.fail("The Study settings callback was not dispatched to Tk.")
        self.app.run_pending()
        worker.join(timeout=2.0)
        self.assertFalse(worker.is_alive(), "The Study bridge worker did not receive the Tk callback result.")
        self.assertEqual(len(result), 1)
        return result[0]

    def test_settings_snapshot_is_authenticated_and_read_on_tk_thread(self):
        main_thread = threading.get_ident()
        callback_threads = []
        snapshot = {
            "version": 2,
            "values": {"study_time": 7200, "active_mode": "cyclic"},
            "editable_keys": ["study_time", "active_mode"],
            "password_configured": True,
            "notes": ["Password values are never exported."],
        }

        def provider():
            callback_threads.append(threading.get_ident())
            return snapshot

        other = self.start_bridge(settings_provider=provider)
        try:
            self.assertEqual(self.metadata()["bridge_protocol"], 2)
            code, body = self.request(self.url(other) + "/settings")
            self.assertEqual(code, 403)
            code, body = self.tk_request(
                self.url(other) + "/settings",
                headers={"X-LxH-Token": other.token},
            )
            self.assertEqual(code, 200)
            self.assertEqual(body["settings"]["values"]["study_time"], 7200)
            self.assertTrue(body["settings"]["password_configured"])
            self.assertNotIn("password", body["settings"]["values"])
            self.assertEqual(callback_threads, [main_thread])
        finally:
            other.cleanup()

    def test_settings_update_is_authenticated_validated_and_dispatched_to_tk(self):
        main_thread = threading.get_ident()
        calls = []
        snapshot = {
            "version": 2,
            "values": {"study_time": 7200},
            "editable_keys": ["study_time"],
            "password_configured": False,
            "notes": [],
        }

        def updater(patch):
            calls.append((threading.get_ident(), patch))
            if "password" in patch:
                raise ValueError("Sensitive Study settings cannot be changed here.")
            return snapshot

        other = self.start_bridge(
            settings_provider=lambda: snapshot,
            settings_updater=updater,
        )
        try:
            code, body = self.request(
                self.url(other) + "/settings", "POST",
                {"token": "wrong-token", "settings": {"study_time": 7200}},
            )
            self.assertEqual(code, 403)
            self.assertEqual(calls, [])

            code, body = self.tk_request(
                self.url(other) + "/settings", "POST",
                {"token": other.token, "settings": {"study_time": 7200}},
            )
            self.assertEqual(code, 200)
            self.assertTrue(body["accepted"])
            self.assertEqual(calls, [(main_thread, {"study_time": 7200})])

            code, body = self.tk_request(
                self.url(other) + "/settings", "POST",
                {"token": other.token, "settings": {"password": "1234"}},
            )
            self.assertEqual(code, 422)
            self.assertIn("Sensitive", body["message"])
            self.assertEqual(len(calls), 2)
        finally:
            other.cleanup()

    def test_settings_endpoint_rejects_oversized_payloads_and_unavailable_provider(self):
        other = self.start_bridge()
        try:
            code, body = self.request(
                self.url(other) + "/settings", "POST",
                b"x" * (65536 + 1),
            )
            self.assertEqual(code, 413)
        finally:
            other.cleanup()

        missing = self.start_bridge(settings_updater=lambda patch: {})
        try:
            code, body = self.request(
                self.url(missing) + "/settings",
                headers={"X-LxH-Token": missing.token},
            )
            self.assertEqual(code, 503)
        finally:
            missing.cleanup()

    def test_bridge_commands_match_notch_buttons_and_python_callbacks(self):
        overlay_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        service_path = os.path.join(
            overlay_root, "src", "LxH.Notch", "Services", "StudyControlBridgeService.cs")
        patch_path = os.path.join(overlay_root, "Apply-LxH-Patches.ps1")
        source_root = os.environ.get("SOURCE_ROOT")
        if not source_root:
            self.fail("SOURCE_ROOT must point to the assembled and patched application source.")
        xaml_path = os.path.join(
            source_root, "LxH-Notch", "src", "LxH.Notch", "Views", "NotchWindow.xaml")

        with open(service_path, encoding="utf-8") as stream:
            service = stream.read()
        with open(patch_path, encoding="utf-8") as stream:
            patch = stream.read()
        with open(xaml_path, encoding="utf-8") as stream:
            xaml = stream.read()

        service_block = service.split("SupportedActions = new(StringComparer.Ordinal)", 1)[1].split("};", 1)[0]
        service_actions = set(re.findall(r'"([a-z_]+)"', service_block))

        marker = "start_study_control_bridge(app, {"
        bridge_start = patch.index(marker)
        bridge_end = patch.index("}, _startup_log, _lxh_notch_status_snapshot)", bridge_start)
        callback_block = patch[bridge_start:bridge_end]
        callback_actions = set(__import__("re").findall(r"(?m)^\s*'([a-z_]+)'\s*:", callback_block))

        ui_actions = set(__import__("re").findall(r'Tag="([a-z_]+)"', xaml))
        self.assertTrue(service_actions, "The Notch bridge action allowlist must not be empty.")
        self.assertEqual(service_actions, callback_actions,
                         "The client allowlist must match the original Study callback map.")
        self.assertEqual(ui_actions, callback_actions,
                         "Each Study callback must have exactly a Notch control button.")
        self.assertEqual(len(ui_actions), len(__import__("re").findall(r'Tag="([a-z_]+)"', xaml)),
                         "Study control button actions must not be duplicated.")


if __name__ == "__main__":
    unittest.main(verbosity=2)
