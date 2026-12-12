"""Dependency-free tests for safe Study settings projection and live updates."""
import importlib.util
import os
import tempfile
import unittest
from datetime import datetime, timedelta

HELPER_PATH = os.path.join(
    os.path.dirname(os.path.dirname(__file__)),
    "src", "LxH.Notch", "StudyEngine", "study_settings_bridge.py",
)
spec = importlib.util.spec_from_file_location("lxh_study_settings_bridge_tested", HELPER_PATH)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class FakeBlocker:
    def __init__(self):
        self.calls = []

    def enable_study_mode(self):
        self.calls.append("study")

    def enable_break_mode(self):
        self.calls.append("break")

    def stop_app_monitor(self):
        self.calls.append("stop-monitor")

    def unblock_websites(self):
        self.calls.append("unblock")


class FixedDateTime(datetime):
    @classmethod
    def now(cls, tz=None):
        fixed = cls(2026, 12, 12, 10, 0, 0)
        return fixed if tz is None else fixed.replace(tzinfo=tz)


def make_namespace():
    now = FixedDateTime(2026, 12, 12, 10, 0, 0)
    cfg = {
        "active_mode": "cyclic",
        "first_break": 600,
        "study_time": 3600,
        "break_time": 1800,
        "parent_break_limit": 2400,
        "daily_reset_time": "06:00",
        "schedule_slots": [],
        "study_sites": ["https://study.example"],
        "reference_sites": [],
        "blocked_sites": ["social.example"],
        "study_apps": [],
        "reference_apps": [],
        "blocked_apps": ["discord.exe"],
        "shortcuts": {"skip_starting_break": "F9"},
        "password": "never-return-this",
        "exit_password": "also-secret",
        "ideal_study_hours": 8.0,
        "opacity": 0.95,
        "window_width": 190,
        "window_height": 84,
        "position_x": 100,
        "position_y": 100,
        "font": "Segoe UI Semibold",
        "font_size": 13,
        "theme": "dark",
    }
    calls = []
    ns = {
        "cfg": cfg,
        "datetime": FixedDateTime,
        "timedelta": timedelta,
        "FIRST_BREAK": 600,
        "STUDY_TIME": 3600,
        "BREAK_TIME": 1800,
        "PARENT_BREAK_LIMIT": 2400,
        "parent_break_left": 1200,
        "parent_break_running": False,
        "parent_break_start_timestamp": None,
        "current_duration": 3600,
        "end_time": now + timedelta(seconds=1800),
        "is_break": False,
        "study_seconds_left": 1800,
        "exited_today": lambda: False,
        "passive_after_completion_today": lambda: False,
        "required_tasks_completed_today": lambda: False,
        "save_config": lambda: calls.append("save-config"),
        "next_reset_timestamp": lambda value: datetime.fromisoformat("2026-12-13T06:00:00"),
        "blocker": FakeBlocker(),
        "save_state": lambda: calls.append("save-state"),
        "update_timer": lambda: calls.append("update-timer"),
        "_last_config_mtime": 0,
        "_last_config_signal_mtime": 0,
        "calls": calls,
    }

    def reload():
        calls.append("reload-config")
        ns["FIRST_BREAK"] = int(cfg.get("first_break", 600))
        ns["STUDY_TIME"] = int(cfg.get("study_time", 3600))
        ns["BREAK_TIME"] = int(cfg.get("break_time", 1800))
        ns["PARENT_BREAK_LIMIT"] = int(cfg.get("parent_break_limit", 2400))

    ns["reload_external_config_if_changed"] = reload
    return ns


class StudySettingsBridgeTests(unittest.TestCase):
    def setUp(self):
        self.ns = make_namespace()
        self.snapshot, self.update = module.create_settings_callbacks(self.ns)

    def test_snapshot_contains_only_approved_settings_and_redacts_passwords(self):
        snapshot = self.snapshot()
        self.assertEqual(snapshot["version"], 2)
        self.assertIn("study_time", snapshot["values"])
        self.assertNotIn("password", snapshot["values"])
        self.assertNotIn("exit_password", snapshot["values"])
        self.assertTrue(snapshot["password_configured"])
        self.assertNotIn("tasks", snapshot["values"])
        self.assertNotIn("state", snapshot["values"])

    def test_unsupported_and_secret_fields_are_rejected_without_mutation(self):
        before = dict(self.ns["cfg"])
        for patch in ({"password": "1234"}, {"exit_today": True}, {"task_file": "x"}):
            with self.assertRaises(ValueError):
                self.update(patch)
        self.assertEqual(self.ns["cfg"], before)
        self.assertEqual(self.ns["calls"], [])

    def test_numeric_ranges_and_schedule_overlap_are_validated(self):
        with self.assertRaises(ValueError):
            self.update({"study_time": 10})
        with self.assertRaises(ValueError):
            self.update({"window_width": 9999})
        with self.assertRaises(ValueError):
            self.update({"schedule_slots": [
                {"name": "Study", "start": "09:00", "end": "11:00", "type": "study"},
                {"name": "Break", "start": "10:30", "end": "11:00", "type": "break"},
            ]})
        self.assertEqual(self.ns["cfg"]["study_time"], 3600)

    def test_list_normalisation_and_valid_settings_update_preserve_elapsed_time(self):
        result = self.update({
            "study_time": 7200,
            "parent_break_limit": 3600,
            "ideal_study_hours": 8.5,
            "blocked_apps": ["Discord.exe", " discord.exe ", "steam.exe"],
        })
        self.assertEqual(result["values"]["study_time"], 7200)
        self.assertEqual(self.ns["cfg"]["blocked_apps"], ["Discord.exe", "steam.exe"])
        self.assertEqual(self.ns["current_duration"], 7200)
        self.assertEqual(self.ns["study_seconds_left"], 5400)
        self.assertEqual(self.ns["end_time"], datetime(2026, 12, 12, 10, 0, 0) + timedelta(seconds=5400))
        self.assertEqual(self.ns["PARENT_BREAK_LIMIT"], 3600)
        self.assertEqual(self.ns["parent_break_left"], 2400)
        self.assertEqual(self.ns["calls"], [
            "save-config", "reload-config", "save-state", "update-timer"
        ])
        self.assertIn("study", self.ns["blocker"].calls)

    def test_parent_break_remaining_uses_already_consumed_allowance(self):
        now = self.ns["datetime"].now()
        self.ns["parent_break_running"] = True
        self.ns["parent_break_start_timestamp"] = now - timedelta(seconds=300)
        self.ns["parent_break_left"] = 900
        self.ns["parent_break_running"] = True
        self.ns["is_break"] = True
        self.ns["current_duration"] = 1800
        self.ns["end_time"] = now + timedelta(seconds=1200)
        self.update({"parent_break_limit": 3600})
        self.assertGreaterEqual(self.ns["parent_break_left"], 0)
        self.assertLessEqual(self.ns["parent_break_left"], 3600)
        self.assertIn("break", self.ns["blocker"].calls)

    def test_snapshot_contains_full_allowlisted_settings_and_redacts_sensitive_fields(self):
        snapshot = self.snapshot()
        self.assertEqual(set(snapshot["editable_keys"]), set(module.EDITABLE_SETTINGS))
        self.assertEqual(set(snapshot["values"]), set(module.EDITABLE_SETTINGS))
        self.assertFalse({"password", "exit_password", "tasks", "timer_state"} & set(snapshot["values"]))

    def test_completed_or_exit_today_session_is_never_restarted(self):
        self.ns["exited_today"] = lambda: True
        with self.assertRaises(RuntimeError):
            self.update({"study_time": 7200})
        self.assertEqual(self.ns["calls"], [])
        self.assertEqual(self.ns["cfg"]["study_time"], 3600)


if __name__ == "__main__":
    unittest.main(verbosity=2)
