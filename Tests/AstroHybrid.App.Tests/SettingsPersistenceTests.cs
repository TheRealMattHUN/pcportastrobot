using System;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class SettingsPersistenceTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Settings-" + Guid.NewGuid());

        [Fact]
        public void FullBuildSettingsFileLoadsAndDropsTheKeysItNoLongerHas()
        {
            WriteSettings(@"{ ""lighting"": 0, ""fps"": 3, ""ultrawide"": false, ""size"": 9, ""fullscreen"": false, ""upscale"": 1,
                ""keyBindings"": { ""Cross"": [""Space"", null] }, ""cheatNoClip"": 1, ""trophyNotificationPosition"": ""top"",
                ""asyncVulkanStaging"": null, ""mouseSensitivity"": 1.5, ""dsSpeaker"": false, ""language"": 2, ""gpu"": 1,
                ""gameDumpPath"": ""D:\\Dump"", ""firstRunComplete"": true }");

            var manager = new SettingsManager(_root);
            var settings = manager.Load();
            Assert.Equal((3840, 2160), (settings.Resolution.Width, settings.Resolution.Height));
            Assert.False(settings.Fullscreen);
            Assert.False(settings.DualSenseSpeaker);
            Assert.Equal(2, settings.Language);
            Assert.Equal(1, settings.Gpu);
            Assert.Equal(@"D:\Dump", settings.GameDumpPath);
            Assert.True(settings.FirstRunComplete);

            manager.Save(settings);
            var saved = File.ReadAllText(manager.GetSettingsPath());
            Assert.DoesNotContain("cheatNoClip", saved);
            Assert.Contains("\"size\": 9", saved);
        }

        [Theory]
        [InlineData(4, 1920, 1080)]
        [InlineData(5, 2560, 1440)]
        [InlineData(6, 2560, 1440)]
        [InlineData(7, 1920, 1080)]
        [InlineData(8, 3840, 2160)]
        [InlineData(10, 960, 540)]
        [InlineData(99, 1920, 1080)]
        [InlineData(-1, 1920, 1080)]
        public void SavedSizesLoadAsA16To9Resolution(int size, int width, int height)
        {
            WriteSettings($"{{ \"size\": {size} }}");
            var resolution = new SettingsManager(_root).Load().Resolution;
            Assert.Equal((width, height), (resolution.Width, resolution.Height));
        }

        private void WriteSettings(string json)
        {
            Directory.CreateDirectory(Path.Combine(_root, "Build"));
            File.WriteAllText(new SettingsManager(_root).GetSettingsPath(), json);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
    }
}
