using System;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class LaunchEnvironmentTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Launch-" + Guid.NewGuid().ToString("N"));
        private readonly LauncherService _launcher;

        public LaunchEnvironmentTests()
        {
            Directory.CreateDirectory(Path.Combine(_root, "Build", "RunHybrid"));
            _launcher = new LauncherService(_root);
        }

        [Fact]
        public void DisplayAndLanguageSettingsReachTheGame()
        {
            var env = _launcher.BuildEnvironmentVariables(
                new AppSettings { Size = 9, Fullscreen = false, Language = 4 }, "NVIDIA GeForce RTX 4050 Laptop GPU", "NVIDIA");
            Assert.Equal("3840", env["KYTY_GPU_WIDTH"]);
            Assert.Equal("2160", env["KYTY_GPU_HEIGHT"]);
            Assert.Equal("0", env["KYTY_GPU_FULLSCREEN"]);
            Assert.Equal("Mailbox", env["KYTY_GPU_PRESENT_MODE"]);
            Assert.Equal("4", env["ANYPS5_LANGUAGE"]);
            Assert.Equal("RTX 4050", env["ANYPS5_GPU"]);
        }

        [Fact]
        public void SpeakerIsSilencedOnlyWhenTurnedOff()
        {
            var on = _launcher.BuildEnvironmentVariables(new AppSettings(), null, null);
            Assert.False(on.ContainsKey("ASTROHYBRID_DS_SPEAKER"));
            Assert.False(on.ContainsKey("ASTROHYBRID_DS_WIRELESS_SPEAKER"));

            var off = _launcher.BuildEnvironmentVariables(new AppSettings { DualSenseSpeaker = false }, null, null);
            Assert.Equal("0", off["ASTROHYBRID_DS_SPEAKER"]);
            Assert.Equal("0", off["ASTROHYBRID_DS_WIRELESS_SPEAKER"]);
        }

        [Theory]
        [InlineData("AMD", "1")]
        [InlineData("amd", "1")]
        [InlineData("NVIDIA", "0")]
        [InlineData("Intel", "0")]
        [InlineData(null, "0")]
        public void OnlyAmdCardsWaitBeforeSignal(string? vendor, string expected)
        {
            var env = _launcher.BuildEnvironmentVariables(new AppSettings(), null, vendor);
            Assert.Equal(expected, env["KYTY_SUBMIT_WAIT_BEFORE_SIGNAL"]);
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
