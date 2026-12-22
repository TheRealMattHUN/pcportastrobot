import importlib.util
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location(
    "patch_game", Path(__file__).resolve().parents[1] / "Tools/linux/patch_game.py")
game = importlib.util.module_from_spec(spec)
spec.loader.exec_module(game)


class GamePatchTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.run_directory = Path(folder.name)
        self.executable = self.run_directory / "AstroBot"

    def patch(self, data: bytes) -> bytes:
        self.executable.write_bytes(data)
        game.main(["--run", str(self.run_directory)])
        return self.executable.read_bytes()

    def test_every_stability_patch_is_applied(self):
        for name, original, patched in game.BASE_PATCHES:
            with self.subTest(name):
                self.assertEqual(self.patch(b"head" + bytes.fromhex(original) + b"tail"),
                                 b"head" + bytes.fromhex(patched) + b"tail")

    def test_unknown_version_is_left_alone(self):
        self.assertEqual(self.patch(b"another version"), b"another version")

    def test_leftover_variants_are_removed(self):
        for name in game.OLD_VARIANTS:
            (self.run_directory / name).write_bytes(b"old")
        unrelated = self.run_directory / "AstroBot-Custom"
        unrelated.write_bytes(b"custom")
        self.patch(b"game")
        self.assertEqual({p.name for p in self.run_directory.iterdir()}, {"AstroBot", unrelated.name})


if __name__ == "__main__":
    unittest.main()
