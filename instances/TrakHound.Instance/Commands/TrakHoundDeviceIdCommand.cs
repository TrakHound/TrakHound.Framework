// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Licenses;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The device-id command, which shows the Device ID that Licenses are issued for, so a License can be requested for an Instance without an Admin interface:
    /// <code>trakhound device-id [--json]</code>
    /// The Device ID alone is written to standard output (so a script can read it), and where it came from to standard error.
    /// With --json, one JSON object is written to standard output instead
    /// </summary>
    public static class TrakHoundDeviceIdCommand
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };


        /// <summary>
        /// Run the command. Returns the process Exit Code (0 when the Device ID was written)
        /// </summary>
        /// <param name="context">Out gets the Device ID, and Error where it came from and any warning</param>
        /// <param name="json">Write one JSON object to Out instead</param>
        /// <param name="information">The Device ID (this device's when null)</param>
        /// <param name="machineName">The machine name (this machine's when null)</param>
        public static int Run(TrakHoundCommandContext context, bool json, TrakHoundDeviceIdInformation information = null, string machineName = null)
        {
            information ??= TrakHoundDeviceId.GetInformation();
            machineName ??= Environment.MachineName;

            if (json)
            {
                context.Out.WriteLine(JsonSerializer.Serialize(new
                {
                    deviceId = information.DeviceId,
                    source = information.Source == TrakHoundDeviceIdSource.Variable ? "variable" : "machineName",
                    machineName = information.Source == TrakHoundDeviceIdSource.MachineName ? machineName : null,
                    container = information.Container,
                    warning = information.Warning
                }, _jsonOptions));
            }
            else
            {
                context.Out.WriteLine(information.DeviceId);
                context.Error.WriteLine(DescribeSource(information, machineName));
                if (information.Warning != null) context.Error.WriteLine($"Warning : {information.Warning}");
            }

            return TrakHoundCommandParser.SuccessExitCode;
        }

        /// <summary>
        /// Where the Device ID came from (ex. "From the machine name 'PLANT-PC-04'")
        /// </summary>
        public static string DescribeSource(TrakHoundDeviceIdInformation information, string machineName)
        {
            if (information.Source == TrakHoundDeviceIdSource.Variable) return $"From {TrakHoundDeviceId.Variable} (container detected : {information.Container})";

            // Renaming the machine changes the Device ID (and the Licenses issued for it no longer apply)
            return $"From the machine name '{machineName}'. Renaming the machine changes the Device ID";
        }
    }
}
