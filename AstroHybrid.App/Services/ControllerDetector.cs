using System;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.Services
{
    public class ControllerDetector
    {
        private const string NoController = "Play with keyboard and mouse, or connect a DualSense";

        public List<ControllerInfo> DetectControllers()
        {
            var controllers = new List<ControllerInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass = 'HIDClass' AND Status = 'OK'");

                foreach (var obj in searcher.Get())
                {
                    var pnpId = obj["PNPDeviceID"]?.ToString() ?? "";
                    var name = DualSenseName(pnpId);
                    if (name != null)
                        controllers.Add(new ControllerInfo { Name = name, InstanceId = pnpId, IsConnected = true });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WMI controller detection error: {ex.Message}");
            }

            if (controllers.Count == 0)
                controllers.Add(new ControllerInfo { Name = NoController });

            return controllers;
        }

        // USB IDs read "HID\VID_054C&PID_0CE6&MI_03\...", Bluetooth ones "HID\{...}_VID&0002054C_PID&0CE6\...".
        // The parent USB interface repeats the numbers, so only the HID child counts.
        internal static string? DualSenseName(string pnpDeviceId)
        {
            var match = Regex.Match(pnpDeviceId, @"^HID\\.*VID[_&](?:0002)?054C.PID[_&](0CE6|0DF2)", RegexOptions.IgnoreCase);
            if (!match.Success) return null;
            return match.Groups[1].Value.Equals("0DF2", StringComparison.OrdinalIgnoreCase) ? "DualSense Edge" : "DualSense";
        }
    }
}
