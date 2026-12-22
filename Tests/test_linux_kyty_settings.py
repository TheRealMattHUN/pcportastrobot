import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location(
    "astrohybrid", Path(__file__).resolve().parents[1] / "Tools/linux/astrohybrid.py")
launcher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(launcher)

BASE = {"KYTY_BASE": "base", "KYTY_TITLE": "base", "KYTY_CPU_RESERVE": "base", "KYTY_HANG_WATCHDOG": "auto",
        "KYTY_FROM_USER": "base", "KYTY_FROM_OPTION": "base", "KYTY_EMPTY": ""}


class KytySettingsTests(unittest.TestCase):
    def game_environment(self, *arguments, title_file='{"KYTY_TITLE": "title"}'):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder / "AstroBot").touch()
            (folder / "u59-preset.json").write_text(json.dumps(BASE))
            (folder / "u59-preset.PPSA21567.json").write_text(title_file)
            with patch.multiple(launcher, KYTY_PRESETS=folder, RUN_HYBRID=folder, refresh_runtime=lambda _: None), \
                    patch.dict(os.environ, {"KYTY_FROM_USER": "user"}), patch.object(os, "chdir"), \
                    patch.object(os, "execve") as start, contextlib.redirect_stdout(io.StringIO()):
                launcher.main(["run", "--hybrid", "--env", "KYTY_FROM_OPTION", "option", *arguments])
            return start.call_args.args[2]

    def test_the_file_only_fills_what_is_not_set(self):
        env = self.game_environment()
        self.assertEqual({name: env.get(name) for name in BASE}, {
            "KYTY_BASE": "base", "KYTY_TITLE": "title", "KYTY_CPU_RESERVE": "cp", "KYTY_HANG_WATCHDOG": "0",
            "KYTY_FROM_USER": "user", "KYTY_FROM_OPTION": "option", "KYTY_EMPTY": None})

    def test_it_can_be_left_out(self):
        env = self.game_environment("--env", "ASTROHYBRID_KYTY_PRESET", "0")
        self.assertNotIn("KYTY_BASE", env)
        self.assertNotIn("KYTY_HANG_WATCHDOG", env)

    def test_a_broken_file_leaves_the_port_settings(self):
        env = self.game_environment(title_file="{")
        self.assertNotIn("KYTY_BASE", env)
        self.assertEqual(env["KYTY_DISPATCH_OVERLAP"], "0")


if __name__ == "__main__":
    unittest.main()
