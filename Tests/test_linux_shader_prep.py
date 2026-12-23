import contextlib
import importlib.util
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location(
    "astrohybrid", Path(__file__).resolve().parents[1] / "Tools/linux/astrohybrid.py")
launcher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(launcher)

# Stands in for the game: records the switches it was started with and prints what Kyty prints.
GAME = """#!/bin/sh
echo "$KYTY_PIPELINE_LIST_PREPARE $KYTY_PIPELINE_LIST_CROSS $(basename "$KYTY_PIPELINE_LIST") $KYTY_CPU_RESERVE" >> runs.txt
mkdir -p _PipelineCache
[ -n "$NO_CACHE" ] || touch _PipelineCache/PPSA21567.bin _PipelineCache/PPSA21567.programs.bin
echo "$RESULT"
"""
DONE = "Prepare shaders: done in 1.0 s"


@unittest.skipIf(os.name == "nt", "runs a shell script as the game")
class ShaderPrepTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.run_dir = Path(folder.name) / "RunHybrid"
        for name in ("libs/kyty_gpu.so", "PipelineLists/PPSA21567.kyplst", "PipelineLists/PPSA21567.hybrid.kyplst"):
            (self.run_dir / name).parent.mkdir(parents=True, exist_ok=True)
            (self.run_dir / name).write_text("x")
        game = self.run_dir / "AstroBot"
        game.write_text(GAME)
        game.chmod(0o755)
        marker = self.run_dir / "_PipelineCache" / "astrohybrid-prepared.txt"
        for name, value in (("RUN_HYBRID", self.run_dir), ("PREPARED_MARKER", marker), ("refresh_runtime", lambda _: None)):
            patcher = patch.object(launcher, name, value)
            patcher.start()
            self.addCleanup(patcher.stop)

    def prepare(self, *arguments, result=DONE):
        with patch.dict(os.environ, {"RESULT": result}), contextlib.redirect_stdout(io.StringIO()):
            return launcher.main(["prepare", *arguments])

    def test_prepares_every_list_with_the_game_settings_once(self):
        self.assertEqual(self.prepare("--check"), launcher.NEEDS_PREPARING)
        self.assertEqual(self.prepare(), 0)
        self.assertEqual((self.run_dir / "runs.txt").read_text().splitlines(),
                         ["1 1 PPSA21567.kyplst cp", "1 1 PPSA21567.hybrid.kyplst cp"])
        self.assertEqual(self.prepare("--check"), 0)

    def test_only_changes_that_affect_shaders_prepare_again(self):
        self.prepare()
        self.assertEqual(self.prepare("--check", "--env", "KYTY_GPU_WIDTH", "3840"), 0)
        self.assertEqual(self.prepare("--check", "--env", "KYTY_GPU_INDEX", "1"), launcher.NEEDS_PREPARING)
        self.assertEqual(self.prepare("--check", "--env", "DRI_PRIME", "1"), launcher.NEEDS_PREPARING)
        (self.run_dir / "libs" / "kyty_gpu.so").write_text("newer")
        self.assertEqual(self.prepare("--check"), launcher.NEEDS_PREPARING)

    def test_key_bindings_reach_the_game_without_preparing_again(self):
        def play(user, *arguments):
            with patch.object(os, "execve") as start, patch.object(os, "chdir"), patch.dict(os.environ, user), \
                    contextlib.redirect_stdout(io.StringIO()):
                launcher.main(["run", "--hybrid", *arguments])
            return start.call_args.args[2].get("ASTROHYBRID_KEYMAP")
        self.assertIsNone(play({}))
        self.prepare()
        for bindings in ("Cross=Space", "Cross=F"):
            (self.run_dir / "keymap.txt").write_text(bindings)
            self.assertEqual(self.prepare("--check"), 0)
            self.assertEqual(play({}), "keymap.txt")
            self.assertEqual(self.prepare("--check"), 0)
        self.assertEqual(play({"ASTROHYBRID_KEYMAP": "/mine.txt"}), "/mine.txt")
        # The launcher could not write the file.
        self.assertEqual(play({}, "--env", "ASTROHYBRID_KEYMAP", ""), "")

    def test_button_prompts_go_with_the_launchers_key_bindings(self):
        self.prepare()

        def play(user, *arguments):
            with patch.object(os, "execve") as start, patch.object(os, "chdir"), patch.dict(os.environ, user), \
                    contextlib.redirect_stdout(io.StringIO()):
                launcher.main(["run", "--hybrid", *arguments])
            return start.call_args.args[2].get("ASTROHYBRID_PROMPTS")
        (self.run_dir / "keymap.txt").write_text("Cross=Space")
        self.assertIsNone(play({}))
        (self.run_dir / "prompts.bin").write_text("table")
        self.assertEqual(play({}), "prompts.bin")
        self.assertEqual(self.prepare("--check"), 0)
        self.assertEqual(play({"ASTROHYBRID_PROMPTS": "0"}), "0")
        self.assertIsNone(play({"ASTROHYBRID_KEYMAP": "/mine.txt"}))
        self.assertIsNone(play({}, "--env", "ASTROHYBRID_KEYMAP", "/mine.txt"))
        self.assertIsNone(play({}, "--env", "ASTROHYBRID_KEYMAP", ""))

    def test_a_driver_update_prepares_again(self):
        driver = self.run_dir / "driver.so"
        driver.write_text("old")
        manifest = self.run_dir / "icd.json"
        manifest.write_text('{"ICD": {"library_path": "%s"}}' % driver)
        choice = ("--env", "VK_DRIVER_FILES", str(manifest))
        self.prepare(*choice)
        self.assertEqual(self.prepare("--check", *choice), 0)
        driver.write_text("newer")
        self.assertEqual(self.prepare("--check", *choice), launcher.NEEDS_PREPARING)

    def test_only_a_finished_and_saved_preparation_counts(self):
        for result in ("Segmentation fault", "Prepare shaders: no usable pipeline list",
                       "Program cache: failed to write x\n" + DONE):
            with self.subTest(result):
                self.prepare()
                with self.assertRaises(SystemExit):
                    self.prepare(result=result)
                self.assertEqual(self.prepare("--check"), launcher.NEEDS_PREPARING)
        self.prepare()
        (self.run_dir / "_PipelineCache" / "PPSA21567.programs.bin").unlink()
        self.assertEqual(self.prepare("--check"), launcher.NEEDS_PREPARING)
        (self.run_dir / "_PipelineCache" / "PPSA21567.bin").unlink()
        with patch.dict(os.environ, {"NO_CACHE": "1"}), self.assertRaises(SystemExit):
            self.prepare()

    def test_never_starts_the_game_instead_of_preparing(self):
        for name, value in (("ASTROHYBRID_CACHE_TITLE_ID", ""), ("APS5_GPU_ENGINE", "stock")):
            with self.subTest(name), self.assertRaises(SystemExit):
                self.prepare("--env", name, value)
        self.assertFalse((self.run_dir / "runs.txt").exists())

    def test_playing_with_other_settings_prepares_again(self):
        def play(*arguments):
            with patch.object(os, "execve"), patch.object(os, "chdir"), contextlib.redirect_stdout(io.StringIO()):
                launcher.main(["run", "--hybrid", *arguments])
        self.prepare()
        play()
        self.assertEqual(self.prepare("--check"), 0)
        play("--env", "KYTY_GPU_INDEX", "1")
        self.assertEqual(self.prepare("--check"), launcher.NEEDS_PREPARING)


if __name__ == "__main__":
    unittest.main()
