// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Xml.Linq;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The Environment Variables the installed Instance runs with : its Windows Service, its systemd service, or its IIS site (web.config).
    /// An install sets the Instance's paths (ex. TRAKHOUND_CONFIGURATION_PATH) only for the service, so a 'trakhound' command run from a shell
    /// reads them here and works on the same files as the service. Only a service that runs this program (the same directory) is read
    /// </summary>
    public class TrakHoundServiceEnvironment
    {
        public const string WindowsServiceName = "TrakHound-Instance";
        public const string SystemdServiceName = "trakhound-instance";

        private const string _webConfigFilename = "web.config";


        /// <summary>
        /// Where the Variables were read from (ex. "the TrakHound-Instance service"), or null when there were none
        /// </summary>
        public string Source { get; }

        public IReadOnlyDictionary<string, string> Variables { get; }


        /// <summary>
        /// An empty Environment (no service)
        /// </summary>
        public TrakHoundServiceEnvironment() : this(null, new Dictionary<string, string>()) { }

        public TrakHoundServiceEnvironment(string source, IReadOnlyDictionary<string, string> variables)
        {
            Source = source;
            Variables = variables ?? new Dictionary<string, string>();
        }


        /// <summary>
        /// Reads the installed service's Environment Variables for the program in the directory. Returns an empty Environment if there is none
        /// </summary>
        public static TrakHoundServiceEnvironment Read(string programDirectory = null)
        {
            programDirectory = Path.GetFullPath(programDirectory ?? AppContext.BaseDirectory);

            try
            {
                if (OperatingSystem.IsWindows())
                {
                    return ReadWebConfig(programDirectory) ?? ReadWindowsService(programDirectory) ?? new TrakHoundServiceEnvironment();
                }

                if (OperatingSystem.IsLinux())
                {
                    return ReadSystemdService(programDirectory) ?? new TrakHoundServiceEnvironment();
                }
            }
            catch
            {
                // Not readable (ex. no permission) : the command uses the shell's Environment and the defaults
            }

            return new TrakHoundServiceEnvironment();
        }

        /// <summary>
        /// Reads the Variables of an IIS site's web.config (aspNetCore > environmentVariables) in the program directory
        /// </summary>
        public static TrakHoundServiceEnvironment ReadWebConfig(string programDirectory)
        {
            var path = Path.Combine(programDirectory, _webConfigFilename);
            if (!File.Exists(path)) return null;

            var variables = new Dictionary<string, string>();
            var document = XDocument.Load(path);
            foreach (var element in document.Descendants("environmentVariable"))
            {
                var name = element.Attribute("name")?.Value;
                if (!string.IsNullOrEmpty(name)) variables[name] = element.Attribute("value")?.Value;
            }

            return variables.Count > 0 ? new TrakHoundServiceEnvironment($"the site's {_webConfigFilename}", variables) : null;
        }

        /// <summary>
        /// Reads the systemd service's Environment (with any 'systemctl edit' drop-ins) when it runs the program in the directory
        /// </summary>
        public static TrakHoundServiceEnvironment ReadSystemdService(string programDirectory)
        {
            var execStart = RunSystemctl("show", SystemdServiceName, "--property=ExecStart", "--value");
            if (string.IsNullOrEmpty(execStart) || !execStart.Contains(Path.Combine(programDirectory, "TrakHound.Instance"), StringComparison.Ordinal)) return null;

            var variables = ParseAssignments(RunSystemctl("show", SystemdServiceName, "--property=Environment", "--value")?.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return variables.Count > 0 ? new TrakHoundServiceEnvironment($"the {SystemdServiceName} service", variables) : null;
        }

        /// <summary>
        /// Reads the Windows Service's Environment (the 'Environment' value of its registry key) when it runs the program in the directory
        /// </summary>
        [SupportedOSPlatform("windows")]
        public static TrakHoundServiceEnvironment ReadWindowsService(string programDirectory)
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{WindowsServiceName}");
            if (key == null) return null;

            var imagePath = key.GetValue("ImagePath") as string;
            if (string.IsNullOrEmpty(imagePath) || !imagePath.Contains(programDirectory.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return null;

            var variables = ParseAssignments(key.GetValue("Environment") as string[]);
            return variables.Count > 0 ? new TrakHoundServiceEnvironment($"the {WindowsServiceName} service", variables) : null;
        }

        /// <summary>
        /// Reads NAME=value assignments
        /// </summary>
        public static Dictionary<string, string> ParseAssignments(IEnumerable<string> assignments)
        {
            var variables = new Dictionary<string, string>();
            if (assignments != null)
            {
                foreach (var assignment in assignments)
                {
                    var index = assignment?.IndexOf('=') ?? -1;
                    if (index > 0) variables[assignment.Substring(0, index)] = assignment.Substring(index + 1);
                }
            }
            return variables;
        }


        private static string RunSystemctl(params string[] arguments)
        {
            var startInfo = new ProcessStartInfo("systemctl")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process == null) return null;

            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000)) return null;

            return process.ExitCode == 0 ? output.Trim() : null;
        }
    }
}
