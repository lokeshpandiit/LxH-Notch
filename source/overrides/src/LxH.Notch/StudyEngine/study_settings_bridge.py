"""Whitelisted settings projection and live application for the original LxH Study engine.

This module deliberately receives the Study module namespace from its bridge hook.
It does not read or write task files, daily records, blocker files or timer-state files.
Passwords are never returned or accepted by the Notch settings bridge.
"""
from datetime import datetime
import math

EDITABLE_SETTINGS = (
    "active_mode", "first_break", "study_time", "break_time",
    "parent_break_limit", "daily_reset_time", "schedule_slots",
    "study_sites", "reference_sites", "blocked_sites",
    "study_apps", "reference_apps", "blocked_apps", "shortcuts",
    "ideal_study_hours", "opacity", "window_width", "window_height",
    "position_x", "position_y", "font", "font_size", "theme",
)

DEFAULTS = {
    "active_mode": "cyclic",
    "first_break": 600,
    "study_time": 9000,
    "break_time": 1800,
    "parent_break_limit": 2400,
    "daily_reset_time": "06:00",
    "schedule_slots": [],
    "study_sites": [],
    "reference_sites": [],
    "blocked_sites": [],
    "study_apps": [],
    "reference_apps": [],
    "blocked_apps": [],
    "shortcuts": {},
    "ideal_study_hours": 8.0,
    "opacity": 0.95,
    "window_width": 190,
    "window_height": 70,
    "position_x": 100,
    "position_y": 100,
    "font": "Segoe UI Semibold",
    "font_size": 13,
    "theme": "dark",
}

INTEGER_RANGES = {
    "first_break": (0, 86400),
    "study_time": (60, 86400),
    "break_time": (0, 86400),
    "parent_break_limit": (0, 86400),
    "window_width": (170, 500),
    "window_height": (84, 220),
    "font_size": (8, 40),
    "position_x": (-32768, 32768),
    "position_y": (-32768, 32768),
}
LIST_SETTINGS = (
    "study_sites", "reference_sites", "blocked_sites",
    "study_apps", "reference_apps", "blocked_apps",
)
SHORTCUT_KEYS = {
    "skip_starting_break", "parent_break_toggle", "parent_break_stop",
    "timer_show_hide", "status", "pause_resume",
}


def _json_copy(value):
    import json
    return json.loads(json.dumps(value, ensure_ascii=False))


def _validate_patch(patch, current):
    if not isinstance(patch, dict) or not patch:
        raise ValueError("Choose at least one Study setting to update.")
    unknown = sorted(set(patch) - set(EDITABLE_SETTINGS))
    if unknown:
        raise ValueError(
            "Unsupported or sensitive settings were rejected: " + ", ".join(unknown[:5])
        )

    clean = {}
    for key, (minimum, maximum) in INTEGER_RANGES.items():
        if key not in patch:
            continue
        value = patch[key]
        if isinstance(value, bool) or not isinstance(value, int) or not minimum <= value <= maximum:
            raise ValueError(f"{key} must be a whole number between {minimum} and {maximum}.")
        clean[key] = int(value)

    if "active_mode" in patch:
        value = patch["active_mode"]
        if value not in ("cyclic", "schedule"):
            raise ValueError("Study mode must be cyclic or schedule.")
        clean["active_mode"] = value

    if "daily_reset_time" in patch:
        value = patch["daily_reset_time"]
        if not isinstance(value, str):
            raise ValueError("Daily reset time must use 24-hour HH:MM format.")
        try:
            parsed = datetime.strptime(value, "%H:%M")
        except ValueError:
            raise ValueError("Daily reset time must use 24-hour HH:MM format.")
        if parsed.strftime("%H:%M") != value:
            raise ValueError("Daily reset time must use 24-hour HH:MM format.")
        clean["daily_reset_time"] = value

    for key in LIST_SETTINGS:
        if key not in patch:
            continue
        values = patch[key]
        if not isinstance(values, list) or len(values) > 120:
            raise ValueError(f"{key} must contain no more than 120 entries.")
        normalised, seen = [], set()
        for item in values:
            if not isinstance(item, str):
                raise ValueError(f"{key} entries must be text.")
            item = item.strip()
            if len(item) > 180 or any(ord(char) < 32 for char in item):
                raise ValueError(f"{key} contains an invalid or overlong entry.")
            folded = item.casefold()
            if item and folded not in seen:
                normalised.append(item)
                seen.add(folded)
        clean[key] = normalised

    if "shortcuts" in patch:
        supplied = patch["shortcuts"]
        if not isinstance(supplied, dict) or set(supplied) - SHORTCUT_KEYS:
            raise ValueError("The shortcut list contains an unsupported command.")
        current_shortcuts = current.get("shortcuts", {})
        merged = dict(current_shortcuts) if isinstance(current_shortcuts, dict) else {}
        for key, value in supplied.items():
            if not isinstance(value, str):
                raise ValueError("Shortcut values must be text.")
            value = value.strip()
            if not value or len(value) > 32 or not all(
                char.isalnum() or char in "_+-" for char in value
            ):
                raise ValueError(f"Shortcut {key} has an invalid format.")
            merged[key] = value
        used = [value.casefold() for value in merged.values() if value]
        if len(used) != len(set(used)):
            raise ValueError("Two Study commands cannot use the same shortcut.")
        clean["shortcuts"] = merged

    if "schedule_slots" in patch:
        supplied = patch["schedule_slots"]
        if not isinstance(supplied, list) or len(supplied) > 64:
            raise ValueError("Schedule must contain no more than 64 slots.")
        slots, intervals = [], []
        for index, slot in enumerate(supplied):
            if not isinstance(slot, dict):
                raise ValueError("Every schedule slot must be an object.")
            name = slot.get("name", f"Slot {index + 1}")
            start, end = slot.get("start"), slot.get("end")
            kind = str(slot.get("type", "study")).lower()
            if not isinstance(name, str) or not name.strip() or len(name) > 80:
                raise ValueError("Schedule slot names must contain 1–80 characters.")
            if kind not in ("study", "break", "free"):
                raise ValueError("Schedule slot type must be Study, Break or Free.")
            try:
                start_time = datetime.strptime(start, "%H:%M")
                end_time = datetime.strptime(end, "%H:%M")
            except (TypeError, ValueError):
                raise ValueError("Schedule times must use 24-hour HH:MM format.")
            if start_time.strftime("%H:%M") != start or end_time.strftime("%H:%M") != end:
                raise ValueError("Schedule times must use 24-hour HH:MM format.")
            start_min = start_time.hour * 60 + start_time.minute
            end_min = end_time.hour * 60 + end_time.minute
            if end_min <= start_min:
                raise ValueError("Each schedule slot must end after it starts.")
            intervals.append((start_min, end_min))
            slots.append({
                "id": str(slot.get("id", f"slot_{index + 1}"))[:40],
                "name": name.strip(),
                "start": start,
                "end": end,
                "type": kind,
            })
        ordered = sorted(intervals)
        for index in range(1, len(ordered)):
            if ordered[index][0] < ordered[index - 1][1]:
                raise ValueError("Schedule slots cannot overlap.")
        effective_mode = patch.get("active_mode", current.get("active_mode", "cyclic"))
        effective_slots = slots if "schedule_slots" in patch else current.get("schedule_slots", [])
        if effective_mode == "schedule" and not effective_slots:
            raise ValueError("Add at least one schedule slot before enabling Schedule mode.")
        clean["schedule_slots"] = slots

    if "ideal_study_hours" in patch:
        value = patch["ideal_study_hours"]
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(float(value)) or not 0.5 <= float(value) <= 24:
            raise ValueError("Ideal daily study target must be between 0.5 and 24 hours.")
        clean["ideal_study_hours"] = round(float(value), 1)

    if "opacity" in patch:
        value = patch["opacity"]
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(float(value)) or not 0.10 <= float(value) <= 1:
            raise ValueError("Timer opacity must be between 0.10 and 1.00.")
        clean["opacity"] = round(float(value), 2)

    for key in ("font", "theme"):
        if key not in patch:
            continue
        value = patch[key]
        if not isinstance(value, str) or not value.strip() or len(value) > 64 or any(ord(char) < 32 for char in value):
            raise ValueError(f"{key} must be short, non-empty text.")
        if key == "theme" and value.lower() not in ("dark", "light"):
            raise ValueError("Timer theme must be dark or light.")
        clean[key] = value.strip()

    return clean


def create_settings_callbacks(namespace):
    """Create settings provider/updater callbacks bound to the original Study module globals."""
    def snapshot():
        config = namespace["cfg"]
        values = {}
        for key in EDITABLE_SETTINGS:
            value = config.get(key, DEFAULTS.get(key))
            values[key] = _json_copy(value)
        return {
            "version": 2,
            "values": values,
            "editable_keys": list(EDITABLE_SETTINGS),
            "password_configured": bool(config.get("password") or config.get("exit_password")),
            "notes": [
                "Password values are never exported by this bridge.",
                "Tasks, daily state, timer-state files and study records remain owned by the original engine.",
                "Timer duration changes preserve elapsed time in the current normal phase.",
            ],
        }

    def update(patch):
        if namespace["exited_today"]() or (
            namespace["passive_after_completion_today"]()
            and namespace["required_tasks_completed_today"]()
        ):
            raise RuntimeError("Study Mode has ended for today; settings cannot restart its blocker.")

        config = namespace["cfg"]
        clean = _validate_patch(patch, config)
        old_first = int(namespace["FIRST_BREAK"])
        old_study = int(namespace["STUDY_TIME"])
        old_break = int(namespace["BREAK_TIME"])
        old_parent_limit = int(namespace["PARENT_BREAK_LIMIT"])
        old_parent_left = int(namespace["parent_break_left"])
        now = namespace["datetime"].now()
        end_time_before = namespace.get("end_time")
        remaining_before = max(0, int((end_time_before - now).total_seconds())) if end_time_before else 0
        current_duration_before = int(namespace["current_duration"])
        elapsed = max(0, current_duration_before - remaining_before)
        is_break = bool(namespace["is_break"])

        phase = None
        if current_duration_before == old_first and is_break:
            phase = "starting_break"
        elif not is_break and current_duration_before == old_study:
            phase = "study"
        elif is_break and current_duration_before == old_break:
            phase = "break"

        config.update(clean)
        if "reference_apps" in clean:
            config["allowed_apps"] = list(config.get("reference_apps", []))
        config["first_break_minutes"] = int(config.get("first_break", old_first)) // 60
        config["study_hours"] = int(config.get("study_time", old_study)) // 3600
        config["study_minutes"] = (int(config.get("study_time", old_study)) % 3600) // 60
        config["break_minutes"] = int(config.get("break_time", old_break)) // 60
        if "daily_reset_time" in clean:
            config["next_reset_at"] = namespace["next_reset_timestamp"](
                config["daily_reset_time"]
            ).isoformat()

        namespace["save_config"]()
        # The Study engine's existing reload path applies its own blocker lists,
        # allowed apps, hotkeys and appearance settings on the Tk thread.
        namespace["reload_external_config_if_changed"]()

        new_parent_limit = int(namespace["PARENT_BREAK_LIMIT"])
        if namespace["parent_break_running"] and namespace.get("parent_break_start_timestamp"):
            used_now = max(0, int((now - namespace["parent_break_start_timestamp"]).total_seconds()))
            used_total = max(0, (old_parent_limit - old_parent_left) + used_now)
        else:
            used_total = max(0, old_parent_limit - old_parent_left)
        namespace["parent_break_left"] = max(0, new_parent_limit - used_total)

        if phase == "starting_break":
            new_duration = int(namespace["FIRST_BREAK"])
        elif phase == "study":
            new_duration = int(namespace["STUDY_TIME"])
        elif phase == "break":
            new_duration = int(namespace["BREAK_TIME"])
        else:
            new_duration = None

        if new_duration is not None:
            remaining = max(0, new_duration - elapsed)
            namespace["current_duration"] = new_duration
            namespace["end_time"] = now + namespace["timedelta"](seconds=remaining)
            if not is_break:
                namespace["study_seconds_left"] = remaining

        # Exit Today and completed-task passive states are never re-blocked.
        if namespace["exited_today"]() or (
            namespace["passive_after_completion_today"]()
            and namespace["required_tasks_completed_today"]()
        ):
            namespace["blocker"].stop_app_monitor()
            namespace["blocker"].unblock_websites()
        else:
            if namespace["parent_break_running"] or namespace["is_break"]:
                namespace["blocker"].enable_break_mode()
            else:
                namespace["blocker"].enable_study_mode()

        namespace["save_state"]()
        namespace["update_timer"]()
        return snapshot()

    return snapshot, update
