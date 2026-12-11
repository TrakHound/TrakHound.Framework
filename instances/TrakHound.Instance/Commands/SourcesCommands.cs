// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Configurations;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Lists and changes the Package Sources ("[configuration path]/[profile]/remotes.config.yaml"), as Packages > Sources does.
    /// A running Instance applies a change within a few seconds
    /// </summary>
    [CommandGroup("sources", "List and Change the Package Sources (remotes.config.yaml)")]
    public class SourcesCommands
    {
        private const string IdDescription = "The ID of the Package Source";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public SourcesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Package Sources")]
        [CommandHelp(null, "trakhound sources list")]
        public bool List(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            var sources = Read(GetFilePath(profile, configurationPath));
            if (sources == null) return false;

            if (json)
            {
                // The Access Token Code is a secret, so only whether there is one is printed
                CommandOutput.Json(Out, sources.Select(o => new
                {
                    o.Id,
                    o.Name,
                    o.BaseUrl,
                    o.Organization,
                    o.AccessTokenName,
                    HasAccessToken = !string.IsNullOrEmpty(o.AccessTokenCode),
                    o.PackageManager
                }));
            }
            else
            {
                CommandOutput.Table(Out, new[] { "ID", "Name", "Base URL", "Organization", "Access Token", "Package Manager" },
                    sources.Select(o => new[] { o.Id, o.Name, o.BaseUrl, o.Organization, o.AccessTokenName ?? (string.IsNullOrEmpty(o.AccessTokenCode) ? "" : "(set)"), o.PackageManager ? "Yes" : "" }));
            }

            return true;
        }

        [Command("add", "Add a Package Source")]
        [CommandHelp(null, "trakhound sources add company --name \"Company Packages\" --url https://packages.example.com --organization Company")]
        public bool Add(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption("The name shown in the Admin Interface (the ID if not specified)")]
            string name = null,
            [CommandOption("The base URL of the Source (ex. https://packages.trakhound.com)")]
            string url = null,
            [CommandOption("The Organization to read Packages from")]
            string organization = null,
            [CommandOption("The name of the Access Token")]
            string tokenName = null,
            [CommandOption("Ask for the Access Token Code (read from the input when not interactive)")]
            bool token = false,
            [CommandOption("The Source is the Package Manager (ex. TrakHound Cloud) that approves Packages for this Instance")]
            bool packageManager = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            id = id?.Trim();
            if (string.IsNullOrEmpty(id)) throw new CommandException("The ID is required");
            if (string.IsNullOrWhiteSpace(url)) throw new CommandException("--url is required");
            if (string.IsNullOrWhiteSpace(organization)) throw new CommandException("--organization is required");

            var filePath = GetFilePath(profile, configurationPath);
            var sources = Read(filePath);
            if (sources == null) return false;

            if (sources.Any(o => o.Id == id))
            {
                Error.WriteLine($"Error : A Source with the ID '{id}' already exists (use 'trakhound sources set' to change it)");
                return false;
            }

            var source = new RemoteConfiguration
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(name) ? id : name.Trim(),
                BaseUrl = ParseUrl(url),
                Organization = organization.Trim(),
                AccessTokenName = string.IsNullOrWhiteSpace(tokenName) ? null : tokenName.Trim(),
                PackageManager = packageManager
            };
            if (token) source.AccessTokenCode = ReadToken();

            sources.Add(source);
            Write(filePath, sources);

            Out.WriteLine($"Added Package Source ({id}) in ({filePath})");
            return true;
        }

        [Command("set", "Change a Package Source")]
        [CommandHelp(null, "trakhound sources set company --url https://packages2.example.com --token")]
        public bool Set(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption("The name shown in the Admin Interface")]
            string name = null,
            [CommandOption("The base URL of the Source")]
            string url = null,
            [CommandOption("The Organization to read Packages from")]
            string organization = null,
            [CommandOption("The name of the Access Token")]
            string tokenName = null,
            [CommandOption("Ask for a new Access Token Code (read from the input when not interactive)")]
            bool token = false,
            [CommandOption("Remove the Access Token (its name and code)")]
            bool clearToken = false,
            [CommandOption("Whether the Source is the Package Manager (true or false)")]
            bool? packageManager = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (token && clearToken) throw new CommandException("Specify --token or --clear-token, not both");

            var filePath = GetFilePath(profile, configurationPath);
            var sources = Read(filePath);
            if (sources == null) return false;

            var source = sources.FirstOrDefault(o => o.Id == id);
            if (source == null)
            {
                Error.WriteLine($"Error : Package Source not Found : {id}");
                return false;
            }

            if (name != null) source.Name = string.IsNullOrWhiteSpace(name) ? source.Id : name.Trim();
            if (url != null) source.BaseUrl = ParseUrl(url);
            if (organization != null)
            {
                if (string.IsNullOrWhiteSpace(organization)) throw new CommandException("--organization can't be empty");
                source.Organization = organization.Trim();
            }
            if (tokenName != null) source.AccessTokenName = string.IsNullOrWhiteSpace(tokenName) ? null : tokenName.Trim();
            if (token) source.AccessTokenCode = ReadToken();
            if (clearToken)
            {
                source.AccessTokenName = null;
                source.AccessTokenCode = null;
            }
            if (packageManager.HasValue) source.PackageManager = packageManager.Value;

            Write(filePath, sources);

            Out.WriteLine($"Updated Package Source ({id}) in ({filePath})");
            return true;
        }

        [Command("remove", "Remove a Package Source")]
        [CommandHelp(null, "trakhound sources remove company")]
        public bool Remove(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var filePath = GetFilePath(profile, configurationPath);
            var sources = Read(filePath);
            if (sources == null) return false;

            if (sources.RemoveAll(o => o.Id == id) == 0)
            {
                Error.WriteLine($"Error : Package Source not Found : {id}");
                return false;
            }

            Write(filePath, sources);

            Out.WriteLine($"Removed Package Source ({id}) from ({filePath})");
            return true;
        }


        private string GetFilePath(string profile, string configurationPath)
        {
            return Path.Combine(TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath, RemotesConfiguration.Filename);
        }

        // The Instance creates the file with the default Source (TrakHound Public) when it starts, so a missing file starts from the same.
        // Null (with the error printed) if the file can't be read, so it isn't replaced
        private List<RemoteConfiguration> Read(string filePath)
        {
            if (!File.Exists(filePath)) return RemotesConfiguration.GetDefault().Remotes.ToList();

            var text = File.ReadAllText(filePath);
            if (string.IsNullOrWhiteSpace(text)) return new List<RemoteConfiguration>();

            var configuration = RemotesConfiguration.Read(filePath);
            if (configuration == null)
            {
                Error.WriteLine($"Error : Unable to read ({filePath}). Check that it is valid YAML");
                return null;
            }

            return configuration.Remotes?.Where(o => o != null).ToList() ?? new List<RemoteConfiguration>();
        }

        private static void Write(string filePath, List<RemoteConfiguration> sources)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

            // Written to a temporary file and then moved over the file, so a running Instance never reads it partially written
            var tempPath = filePath + ".tmp";
            RemotesConfiguration.Write(new RemotesConfiguration { Remotes = sources }, tempPath);
            File.Move(tempPath, filePath, true);
        }

        private static string ParseUrl(string url)
        {
            // The same rule as the Sources page
            if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new CommandException($"Invalid URL : '{url}' (enter a full http:// or https:// URL)");
            }

            return url.Trim().TrimEnd('/');
        }

        private string ReadToken()
        {
            var code = _context.ReadSecret("Access Token Code");
            if (string.IsNullOrWhiteSpace(code)) throw new CommandException("No Access Token Code was entered");
            return code.Trim();
        }
    }
}
