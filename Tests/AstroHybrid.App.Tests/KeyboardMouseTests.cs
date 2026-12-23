using System;
using System.IO;
using System.Runtime.InteropServices;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using AstroHybrid.Input;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class KeyboardMouseTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Billentyűk-" + Guid.NewGuid().ToString("N"));
        private readonly string _runHybrid;

        public KeyboardMouseTests()
        {
            _runHybrid = Path.Combine(_root, "Build", "RunHybrid");
            Directory.CreateDirectory(_runHybrid);
        }

        // The scan code is in bits 16 to 23 of a key message, the extended flag in bit 24.
        [Theory]
        [InlineData(0x0011, "W")]
        [InlineData(0x0056, "NonUSBackslash")]
        [InlineData(0x001C, "Return")]
        [InlineData(0x011C, "Keypad Enter")]
        [InlineData(0x0047, "Keypad 7")]
        [InlineData(0x0147, "Home")]
        [InlineData(0x001D, "Left Ctrl")]
        [InlineData(0x011D, "Right Ctrl")]
        [InlineData(0x0036, "Right Shift")]
        [InlineData(0x0145, "Numlock")]
        [InlineData(0x0045, "Pause")]
        [InlineData(0x015B, null)]
        public void KeyMessagesGiveTheSdlName(int scanCode, string? expected)
        {
            Assert.Equal(expected, WindowsKeyboard.KeyName(0, (long)scanCode << 16 | 1));
        }

        [Theory]
        [InlineData(0x20, "Space")]
        [InlineData(0x13, "Pause")]
        public void AKeyWithoutAScanCodeIsFoundByItsVirtualKey(int virtualKey, string expected)
        {
            Assert.Equal(expected, WindowsKeyboard.KeyName(virtualKey, 1));
        }

        [Fact]
        public void LabelsFollowTheKeyboardLayout()
        {
            var layout = LoadKeyboardLayout("0000040E", 0);
            Assert.NotEqual(IntPtr.Zero, layout);
            try
            {
                var hungarian = WindowsKeyboard.ReadLayout(layout);
                Assert.Equal("Y", PhysicalKeys.Label("Z", hungarian));
                Assert.Equal("Z", PhysicalKeys.Label("Y", hungarian));
                Assert.Equal("Ő", PhysicalKeys.Label("[", hungarian));
                Assert.Equal("Í", PhysicalKeys.Label("NonUSBackslash", hungarian));
                Assert.Equal("0", PhysicalKeys.Label("`", hungarian));
            }
            finally
            {
                UnloadKeyboardLayout(layout);
            }
        }

        [Fact]
        public void BindingsReachTheGameAndDoNotPrepareTheShadersAgain()
        {
            Directory.CreateDirectory(Path.Combine(_runHybrid, "PipelineLists"));
            File.WriteAllText(ShaderPrep.ListPath(_runHybrid), "list");
            File.WriteAllText(Path.Combine(_runHybrid, "AstroBot.exe"), "game");
            var launcher = new LauncherService(_root);
            var settings = new AppSettings();
            var before = launcher.BuildEnvironmentVariables(settings, null, null);
            Assert.Equal("keymap.txt", before["ASTROHYBRID_KEYMAP"]);
            Assert.Contains("Cross=Space", File.ReadAllLines(Path.Combine(_runHybrid, "keymap.txt")));
            ShaderPrep.MarkDone(_runHybrid, before);

            KeyBindings.Assign(settings, "Cross", 0, "Mouse:X1");
            settings.MouseSensitivity = 3;
            var after = launcher.BuildEnvironmentVariables(settings, null, null);
            Assert.Contains("Cross=Mouse:X1", File.ReadAllLines(Path.Combine(_runHybrid, "keymap.txt")));
            Assert.False(ShaderPrep.Needed(_runHybrid, after));
        }

        [Fact]
        public void TheGameStartsWithItsDefaultsWhenTheFileCannotBeWritten()
        {
            Directory.CreateDirectory(Path.Combine(_runHybrid, "keymap.txt"));
            Assert.False(new LauncherService(_root).BuildEnvironmentVariables(new AppSettings(), null, null).ContainsKey("ASTROHYBRID_KEYMAP"));
        }

        [Fact]
        public void AnOldFileThatCannotBeReplacedDoesNotReachTheGame()
        {
            var path = Path.Combine(_runHybrid, "keymap.txt");
            File.WriteAllText(path, "Cross=F");
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.Equal("0", new LauncherService(_root).BuildEnvironmentVariables(new AppSettings(), null, null)["ASTROHYBRID_KEYMAP"]);
            Assert.True(File.Exists(path));
        }

        [Fact]
        public void AFileThePlayerSetStays()
        {
            Environment.SetEnvironmentVariable("ASTROHYBRID_KEYMAP", "mine.txt");
            try
            {
                Assert.False(new LauncherService(_root).BuildEnvironmentVariables(new AppSettings(), null, null).ContainsKey("ASTROHYBRID_KEYMAP"));
            }
            finally
            {
                Environment.SetEnvironmentVariable("ASTROHYBRID_KEYMAP", null);
            }
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadKeyboardLayout(string name, uint flags);

        [DllImport("user32.dll")]
        private static extern bool UnloadKeyboardLayout(IntPtr layout);
    }
}
