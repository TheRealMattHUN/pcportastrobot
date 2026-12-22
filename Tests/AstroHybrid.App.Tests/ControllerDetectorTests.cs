using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class ControllerDetectorTests
    {
        [Theory]
        [InlineData(@"HID\VID_054C&PID_0CE6&MI_03\8&1A2B3C4D&0&0000", "DualSense")]
        [InlineData(@"HID\{00001124-0000-1000-8000-00805F9B34FB}_VID&0002054C_PID&0CE6\9&1A2B3C4D&0&0000", "DualSense")]
        [InlineData(@"HID\VID_054C&PID_0DF2&MI_03\8&1A2B3C4D&0&0000", "DualSense Edge")]
        [InlineData(@"USB\VID_054C&PID_0CE6&MI_03\7&1A2B3C4D&0&0003", null)]
        [InlineData(@"HID\VID_054C&PID_09CC&MI_03\8&1A2B3C4D&0&0000", null)]
        [InlineData(@"HID\VID_045E&PID_0B13&IG_00\8&1A2B3C4D&0&0000", null)]
        [InlineData("", null)]
        public void RecognisesOnlyDualSenseControllers(string pnpDeviceId, string? expected)
        {
            Assert.Equal(expected, ControllerDetector.DualSenseName(pnpDeviceId));
        }
    }
}
