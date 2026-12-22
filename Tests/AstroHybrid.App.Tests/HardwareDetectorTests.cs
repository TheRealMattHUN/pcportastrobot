using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class HardwareDetectorTests
    {
        [Theory]
        [InlineData(1920, 1080, 0, 2)]
        [InlineData(2560, 1440, 0, 3)]
        [InlineData(3840, 2160, 0, 9)]
        [InlineData(3840, 2160, 8192, 3)]
        [InlineData(3440, 1440, 0, 3)]
        [InlineData(5120, 2160, 8192, 3)]
        [InlineData(3360, 1050, 0, 1)]
        [InlineData(1024, 600, 0, 10)]
        [InlineData(0, 0, 0, 2)]
        public void RecommendsLargestFittingPresetForDisplay(int width, int height, int vram, int expected)
        {
            var pc = new HardwareInfo { ScreenWidth = width, ScreenHeight = height, Gpus = { new GpuAdapter { VramMb = vram } } };
            Assert.Equal(expected, HardwareDetector.RecommendResolution(pc));
            Assert.False(HardwareDetector.ResolutionExceedsDisplay(pc, Preset(expected)));
        }

        [Fact]
        public void WarnsWhenOnlySmallestPresetAvailableStillExceedsDisplay()
        {
            var pc = new HardwareInfo { ScreenWidth = 800, ScreenHeight = 480 };
            int size = HardwareDetector.RecommendResolution(pc);
            Assert.Equal(10, size);
            Assert.True(HardwareDetector.ResolutionExceedsDisplay(pc, Preset(size)));
        }

        [Fact]
        public void WarnsAboutManualFourKOnUltrawideDisplay()
        {
            var pc = new HardwareInfo { ScreenWidth = 3440, ScreenHeight = 1440 };
            Assert.True(HardwareDetector.ResolutionExceedsDisplay(pc, Preset(9)));
            Assert.False(HardwareDetector.ResolutionExceedsDisplay(pc, Preset(3)));
        }

        [Fact]
        public void AutomaticPrefersTheDiscreteCardOverTheOneDrivingTheScreen()
        {
            var pc = new HardwareInfo
            {
                Gpus =
                {
                    new GpuAdapter { Name = "Intel UHD", IsIntegrated = true, IsPrimaryDisplay = true },
                    new GpuAdapter { Name = "Discrete", IsDiscrete = true },
                }
            };
            Assert.Equal("Discrete", pc.GpuName);
            pc.SelectGpu(0);
            Assert.Equal("Intel UHD", pc.GpuName);
        }

        private static ResolutionPreset Preset(int id) => new AppSettings { Size = id }.Resolution;
    }
}
