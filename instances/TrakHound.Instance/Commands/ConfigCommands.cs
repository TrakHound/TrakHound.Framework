// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using System.Text.RegularExpressions;
using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Configurations;
using TrakHound.Functions;
using TrakHound.Groups;
using TrakHound.Instances;
using TrakHound.Mcp;
using TrakHound.Packages;
using TrakHound.Security;
using TrakHound.Services;
using TrakHound.Workers;
using TrakHound.Zones;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Works on the Configuration files of a Profile directory ("[configuration path]/[profile]/[category]/[id].yaml") through TrakHoundConfigurationProfile,
    /// so files are read and saved the same way the Instance does (secrets encrypted, saved to a temporary file and moved into place).
    /// A running Instance watches these directories and applies the changes
    /// </summary>
    [CommandGroup("config", "List, Add, Change, Remove and Validate the Configurations and Variables of a Configuration Profile")]
    public class ConfigCommands
    {
        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;

        private const string CategoryDescription = "The Configuration Category (api, app, function, group, identity, mcp, router, service, worker or zone)";

        // Properties that identify the Configuration (or aren't stored), so they can't be changed with --property
        private static readonly string[] _reservedProperties = new string[] { "Id", "Category", "Path", "Hash", "Parameters" };

        // The Configuration Categories that can be Zone Members (ex. "worker:my-worker")
        private static readonly HashSet<string> _memberCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            TrakHoundApiConfiguration.ConfigurationCategory,
            TrakHoundAppConfiguration.ConfigurationCategory,
            TrakHoundFunctionConfiguration.ConfigurationCategory,
            TrakHoundWorkerConfiguration.ConfigurationCategory
        };

        // $${...} (escaped) or ${name} / ${env:NAME}, as TrakHoundConfigurationVariables replaces them
        private static readonly Regex _variableReferenceRegex = new Regex(@"\$\$\{|\$\{(env:)?([A-Za-z0-9_.\-]+)\}", RegexOptions.Compiled);

        // The Categories the Instance loads, and the Type each is read as
        private static readonly Dictionary<string, ConfigurationCategory> _categories = TrakHoundConfigurationCategories.Names
            .Select(ConfigurationCategory.Create)
            .ToDictionary(o => o.Name, StringComparer.OrdinalIgnoreCase);


        public ConfigCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Configurations in a Configuration Profile")]
        [CommandHelp(null, "trakhound config list --category worker")]
        public bool List(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption("The Category of the Configurations to list. If not specified, every Category is listed", "-c")]
            string category = null
            )
        {
            var categories = category != null ? new[] { GetCategory(category) } : _categories.Values.OrderBy(o => o.Name).ToArray();
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out var errors);
            if (configurationProfile == null) return false;

            var rows = new List<string[]>();
            foreach (var configurationCategory in categories)
            {
                foreach (var configuration in configurationCategory.Read(configurationProfile).OrderBy(o => o.Id))
                {
                    rows.Add(new string[]
                    {
                        configurationCategory.Name,
                        configuration.Id,
                        GetPropertyValue(configuration, "Name"),
                        GetPropertyValue(configuration, "PackageId"),
                        Path.GetRelativePath(configurationProfile.Path, configuration.Path)
                    });
                }
            }

            if (rows.Count > 0)
            {
                PrintTable(new string[] { "Category", "ID", "Name", "Package", "File" }, rows);
            }
            else
            {
                Out.WriteLine($"No Configurations Found in ({configurationProfile.Path})");
            }

            return errors.Count == 0;
        }

        [Command("get", "Print the YAML of a Configuration")]
        [CommandHelp(null, "trakhound config get worker my-worker")]
        public bool Get(
            [CommandParameter(CategoryDescription)]
            string category,
            [CommandParameter("The ID of the Configuration")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var configurationCategory = GetCategory(category);
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out _);
            if (configurationProfile == null) return false;

            var configuration = Find(configurationProfile, configurationCategory, id);
            if (configuration == null)
            {
                Error.WriteLine($"Error : Configuration not Found : ({configurationCategory.Name} : {id})");
                return false;
            }

            // The file as stored (secret Parameters are encrypted when the file is read)
            Out.Write(File.ReadAllText(configuration.Path));
            return true;
        }

        [Command("add", "Add a Configuration from a YAML file, or replace the Configuration with the same ID")]
        [CommandHelp(null, "trakhound config add worker ./my-worker.yaml")]
        public bool Add(
            [CommandParameter(CategoryDescription)]
            string category,
            [CommandParameter("The path of the YAML file to read the Configuration from")]
            string file,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption("The ID of the Configuration. If not specified, the 'id' in the file is used (or the filename if the file has none)")]
            string id = null
            )
        {
            var configurationCategory = GetCategory(category);
            var filePath = _context.ResolvePath(file);

            if (!File.Exists(filePath))
            {
                Error.WriteLine($"Error : File not Found : ({filePath})");
                return false;
            }

            ITrakHoundConfiguration configuration;
            try
            {
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .IgnoreUnmatchedProperties()
                    .Build();

                configuration = (ITrakHoundConfiguration)deserializer.Deserialize(File.ReadAllText(filePath), configurationCategory.Type);
            }
            catch (Exception ex)
            {
                Error.WriteLine($"Error : Unable to read a {configurationCategory.Name} Configuration from ({filePath}) : {ex.Message}");
                return false;
            }

            if (configuration == null)
            {
                Error.WriteLine($"Error : The file is empty : ({filePath})");
                return false;
            }

            if (!string.IsNullOrEmpty(id)) SetId(configuration, id);
            else if (string.IsNullOrEmpty(configuration.Id)) SetId(configuration, Path.GetFileNameWithoutExtension(filePath));

            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, true, out var errors);
            if (configurationProfile == null) return false;

            var existing = Find(configurationProfile, configurationCategory, configuration.Id);
            if (existing == null && !CanAdd(configurationCategory, configuration.Id)) return false;
            configuration.Path = existing?.Path;

            return Save(configurationProfile, configuration, existing != null, errors);
        }

        [Command("set", "Change the Parameters or Properties of a Configuration (it is created if it doesn't exist)")]
        [CommandHelp(null, "trakhound config set worker my-worker --property packageId=MyCompany.MyWorker --property packageVersion=* --param interval=5000")]
        public bool Set(
            [CommandParameter(CategoryDescription)]
            string category,
            [CommandParameter("The ID of the Configuration")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption("A Parameter to set, as name=value. Can be repeated")]
            string[] param = null,
            [CommandOption("The name of a Parameter to remove. Can be repeated")]
            string[] removeParam = null,
            [CommandOption("A Property to set, as name=value (ex. packageId=MyCompany.MyWorker). Lists are comma separated. Can be repeated")]
            string[] property = null
            )
        {
            var configurationCategory = GetCategory(category);

            if (param.IsNullOrEmpty() && removeParam.IsNullOrEmpty() && property.IsNullOrEmpty())
            {
                throw new CommandException("Nothing to set. Specify --param, --remove-param or --property");
            }

            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, true, out var errors);
            if (configurationProfile == null) return false;

            var configuration = Find(configurationProfile, configurationCategory, id);
            var exists = configuration != null;
            if (!exists)
            {
                if (!CanAdd(configurationCategory, id)) return false;
                configuration = (ITrakHoundConfiguration)Activator.CreateInstance(configurationCategory.Type);
                SetId(configuration, id);
            }

            if (!property.IsNullOrEmpty())
            {
                foreach (var value in property)
                {
                    var (name, propertyValue) = SplitNameValue(value, "--property");
                    SetProperty(configuration, name, propertyValue);
                }
            }

            if (!param.IsNullOrEmpty() || !removeParam.IsNullOrEmpty())
            {
                var parametersProperty = configuration.GetType().GetProperty("Parameters");
                if (parametersProperty?.PropertyType != typeof(Dictionary<string, object>))
                {
                    throw new CommandException($"{configurationCategory.Name} Configurations have no Parameters");
                }

                var parameters = (Dictionary<string, object>)parametersProperty.GetValue(configuration);
                if (parameters == null)
                {
                    parameters = new Dictionary<string, object>();
                    parametersProperty.SetValue(configuration, parameters);
                }

                if (!param.IsNullOrEmpty())
                {
                    foreach (var value in param)
                    {
                        // Stored as strings, the same as Parameters read from YAML
                        var (name, parameterValue) = SplitNameValue(value, "--param");
                        parameters[name] = parameterValue;
                    }
                }

                if (!removeParam.IsNullOrEmpty())
                {
                    foreach (var name in removeParam)
                    {
                        if (!parameters.Remove(name)) Out.WriteLine($"Warning : Parameter not Found : {name}");
                    }
                }
            }

            return Save(configurationProfile, configuration, exists, errors);
        }

        [Command("remove", "Remove a Configuration")]
        [CommandHelp(null, "trakhound config remove worker my-worker")]
        public bool Remove(
            [CommandParameter(CategoryDescription)]
            string category,
            [CommandParameter("The ID of the Configuration")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var configurationCategory = GetCategory(category);
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out _);
            if (configurationProfile == null) return false;

            var configuration = Find(configurationProfile, configurationCategory, id);
            if (configuration == null)
            {
                Error.WriteLine($"Error : Configuration not Found : ({configurationCategory.Name} : {id})");
                return false;
            }

            // The Modules are taken out of a removed Group first (as Configuration > Groups does), so none is left naming a Group that doesn't exist
            if (configurationCategory.Name == TrakHoundGroupConfiguration.ConfigurationCategory)
            {
                if (!RemoveGroupMembers(configurationProfile, configuration.Id)) return false;
            }

            Out.Write($"Removing Configuration ({configurationCategory.Name} : {configuration.Id}) from ({configuration.Path})..");
            File.Delete(configuration.Path);
            Out.WriteLine("Done");

            // A host App's extensions file goes with it (as the Configuration Profile and the Admin interface remove it)
            if (configurationCategory.Name == TrakHoundAppConfiguration.ConfigurationCategory)
            {
                configurationProfile.Delete(TrakHoundAppExtensionsConfiguration.ConfigurationCategory, configuration.Id);
            }

            return true;
        }


        [Command("validate", "Check a Configuration Profile for problems that stop Configurations from loading")]
        [CommandHelp(null, "trakhound config validate")]
        public bool Validate(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null
            )
        {
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out var profileErrors);
            if (configurationProfile == null) return false;

            var errorCount = 0;
            var warningCount = 0;
            void Error(string message) { errorCount++; Out.WriteLine($"Error : {message}"); }
            void Warning(string message) { warningCount++; Out.WriteLine($"Warning : {message}"); }

            // Files that can't be read (or have no Id) are reported by the Profile
            var configurations = _categories.Values.OrderBy(o => o.Name).SelectMany(o => o.Read(configurationProfile)).ToList();

            foreach (var duplicate in configurations.GroupBy(o => (o.Category, o.Id)).Where(o => o.Count() > 1))
            {
                Error($"{duplicate.Key.Category} : {duplicate.Key.Id} : Duplicate ID in {string.Join(", ", duplicate.Select(o => $"({o.Path})"))}");
            }

            var packagesPath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath, packagePath).PackagePath;
            var installedPackages = TrakHoundPackage.GetInstalled(packagesPath)?.ToList() ?? new List<TrakHoundPackage>();

            // A Router ID can be a Router's ID or Name, or a Service ID (the Service's direct Router)
            var routerKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var configuration in configurations)
            {
                if (configuration.Category == TrakHoundServiceRouterConfiguration.ConfigurationCategory)
                {
                    routerKeys.Add(configuration.Id);
                    var name = GetPropertyValue(configuration, "Name");
                    if (!string.IsNullOrEmpty(name)) routerKeys.Add(name);
                }
                else if (configuration.Category == TrakHoundServiceConfiguration.ConfigurationCategory)
                {
                    routerKeys.Add(configuration.Id);
                }
            }

            var variables = TrakHoundConfigurationVariables.Read(configurationProfile.Path);
            var keyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configurationProfile.Path)), TrakHoundSecrets.KeyFilename);

            foreach (var variable in variables)
            {
                if (TrakHoundSecrets.IsEncrypted(variable.Value) && TrakHoundSecrets.Decrypt(variable.Value) == null)
                {
                    Error($"Variable {variable.Key} : Can't be decrypted with the key in ({keyPath})");
                }
            }

            // A duplicate is reported once (above), so only the first file with each ID is checked
            foreach (var configuration in configurations.GroupBy(o => (o.Category, o.Id)).Select(o => o.First()))
            {
                var label = $"{configuration.Category} : {configuration.Id}";

                if (configuration.GetType().GetProperty("PackageId") != null)
                {
                    var packageId = GetPropertyValue(configuration, "PackageId");
                    var packageVersion = GetPropertyValue(configuration, "PackageVersion");

                    if (string.IsNullOrEmpty(packageId))
                    {
                        Error($"{label} : No packageId");
                    }
                    else if (string.IsNullOrEmpty(packageVersion))
                    {
                        // The Module Manager needs a Version to resolve
                        Error($"{label} : No packageVersion, so the Instance doesn't load it. Use '*' for the latest installed version");
                    }
                    else
                    {
                        var installedVersions = installedPackages.Where(o => string.Equals(o.Id, packageId, StringComparison.OrdinalIgnoreCase)).Select(o => o.Version).ToList();
                        if (installedVersions.Count == 0)
                        {
                            Error($"{label} : Package {packageId} isn't installed in ({packagesPath})");
                        }
                        else if (!installedVersions.Any(o => TrakHoundPackageDependency.IsSatisfiedBy(new TrakHoundPackageDependency(packageId, packageVersion), o)))
                        {
                            Error($"{label} : No installed version of {packageId} matches {packageVersion} (installed : {string.Join(", ", installedVersions)})");
                        }
                    }
                }

                var routerId = GetPropertyValue(configuration, "RouterId");
                if (!string.IsNullOrEmpty(routerId) && !routerKeys.Contains(routerId))
                {
                    Error($"{label} : Router {routerId} isn't configured (no Router with that ID or Name, and no Service with that ID)");
                }

                var groupId = GetPropertyValue(configuration, "GroupId");
                if (!string.IsNullOrEmpty(groupId) && !configurations.Any(o => o.Category == TrakHoundGroupConfiguration.ConfigurationCategory && o.Id == groupId))
                {
                    Warning($"{label} : Group {groupId} isn't configured");
                }

                if (configuration is TrakHoundZoneConfiguration zone && zone.Members != null)
                {
                    foreach (var member in zone.Members.Where(o => !string.IsNullOrEmpty(o) && !o.Contains('*')))
                    {
                        var separator = member.IndexOf(':');
                        var memberCategory = separator > 0 ? member.Substring(0, separator) : null;
                        var memberId = separator > 0 ? member.Substring(separator + 1) : null;

                        // A Group ("group:{groupId}") stands for every Module in it
                        if (memberCategory == null || !(_memberCategories.Contains(memberCategory) || memberCategory == TrakHoundGroupConfiguration.ConfigurationCategory))
                        {
                            Warning($"{label} : Member {member} isn't a Member ID (ex. \"worker:my-worker\") or a Group (ex. \"group:my-group\")");
                        }
                        else if (!configurations.Any(o => o.Category == memberCategory && o.Id == memberId))
                        {
                            Warning($"{label} : Member {member} isn't configured");
                        }
                    }
                }

                if (configuration.GetType().GetProperty("Parameters")?.GetValue(configuration) is Dictionary<string, object> parameters)
                {
                    foreach (var parameter in parameters)
                    {
                        if (parameter.Value is not string value) continue;

                        if (TrakHoundSecrets.IsEncrypted(value) && TrakHoundSecrets.Decrypt(value) == null)
                        {
                            Error($"{label} : Parameter {parameter.Key} can't be decrypted with the key in ({keyPath})");
                        }

                        foreach (Match match in _variableReferenceRegex.Matches(value))
                        {
                            if (match.Value == "$${" || match.Groups[1].Success) continue;

                            var variableName = match.Groups[2].Value;
                            if (!variables.ContainsKey(variableName))
                            {
                                Error($"{label} : Parameter {parameter.Key} references ${{{variableName}}}, which isn't defined in {TrakHoundConfigurationVariables.Filename}");
                            }
                        }
                    }
                }
            }

            var instanceConfigurationPath = Path.Combine(configurationProfile.Path, TrakHoundInstanceConfiguration.Filename);
            if (File.Exists(instanceConfigurationPath))
            {
                // Settings can reference the Profile's Variables (ex. "httpPort: ${port}"), resolved the way the Instance resolves them
                var profileVariables = TrakHoundConfigurationVariables.Read(configurationProfile.Path);
                var instanceConfiguration = TrakHoundInstanceConfiguration.Read(instanceConfigurationPath, value => TrakHoundConfigurationVariables.Resolve(value, profileVariables));
                if (instanceConfiguration == null)
                {
                    Error($"{TrakHoundInstanceConfiguration.Filename} : Can't be read ({instanceConfigurationPath})");
                }
                else
                {
                    foreach (var reference in instanceConfiguration.UnresolvedReferences)
                    {
                        Warning($"{TrakHoundInstanceConfiguration.Filename} : {reference} isn't defined here, so the default is used unless the Instance has the Variable (or Environment Variable)");
                    }
                    if (instanceConfiguration.HttpPort < 1 || instanceConfiguration.HttpPort > 65535) Error($"{TrakHoundInstanceConfiguration.Filename} : httpPort {instanceConfiguration.HttpPort} isn't a valid port");
                    if (instanceConfiguration.AdminHttpPort < 0 || instanceConfiguration.AdminHttpPort > 65535) Error($"{TrakHoundInstanceConfiguration.Filename} : adminHttpPort {instanceConfiguration.AdminHttpPort} isn't a valid port");
                    if (instanceConfiguration.AdminHttpPort != 0 && instanceConfiguration.AdminHttpPort == instanceConfiguration.HttpPort) Error($"{TrakHoundInstanceConfiguration.Filename} : adminHttpPort is the same as httpPort (use 0 to serve the Admin interface on the HTTP port)");
                }
            }

            errorCount += profileErrors.Count;

            Out.WriteLine();
            if (errorCount == 0 && warningCount == 0) Out.WriteLine($"No problems found in ({configurationProfile.Path}) : {configurations.Count} Configurations");
            else Out.WriteLine($"{errorCount} Errors and {warningCount} Warnings in ({configurationProfile.Path}) : {configurations.Count} Configurations");

            return errorCount == 0;
        }

        [Command("variables", "List the Variables of a Configuration Profile")]
        [CommandHelp(null, "trakhound config variables")]
        public bool Variables(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out _);
            if (configurationProfile == null) return false;

            // Values as stored (secrets are encrypted when the file is read)
            var variables = TrakHoundConfigurationVariables.Read(configurationProfile.Path);
            if (variables.Count > 0)
            {
                PrintTable(new string[] { "Name", "Value" }, variables.OrderBy(o => o.Key, StringComparer.OrdinalIgnoreCase).Select(o => new string[] { o.Key, o.Value }).ToList());
            }
            else
            {
                Out.WriteLine($"No Variables Found in ({TrakHoundConfigurationVariables.GetPath(configurationProfile.Path)})");
            }

            return true;
        }

        [Command("set-variable", "Add or change a Variable of a Configuration Profile")]
        [CommandHelp(null, "trakhound config set-variable dbHost sql01")]
        public bool SetVariable(
            [CommandParameter("The name of the Variable (letters, numbers, '_', '.' and '-')")]
            string name,
            [CommandParameter("The value. Secrets (ex. dbPassword) are encrypted. Use ${env:NAME} to read it from an Environment Variable of the Instance")]
            string value,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (!TrakHoundConfigurationVariables.IsValidName(name))
            {
                throw new CommandException($"Invalid Variable name : {name} (letters, numbers, '_', '.' and '-')");
            }

            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, true, out _);
            if (configurationProfile == null) return false;

            var variables = TrakHoundConfigurationVariables.Read(configurationProfile.Path);
            var exists = variables.ContainsKey(name);
            variables[name] = value ?? "";

            TrakHoundConfigurationVariables.Save(configurationProfile.Path, variables);

            Out.WriteLine($"{(exists ? "Updated" : "Added")} Variable ({name}) in ({TrakHoundConfigurationVariables.GetPath(configurationProfile.Path)}).{(workspace == null ? " Restart the Instance to apply it" : null)}");
            return true;
        }

        [Command("remove-variable", "Remove a Variable from a Configuration Profile")]
        [CommandHelp(null, "trakhound config remove-variable dbHost")]
        public bool RemoveVariable(
            [CommandParameter("The name of the Variable")]
            string name,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.WorkspaceDescription)]
            string workspace = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription + " (it holds the Workspaces)")]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var configurationProfile = OpenProfile(profile, workspace, dataPath, configurationPath, false, out _);
            if (configurationProfile == null) return false;

            var variables = TrakHoundConfigurationVariables.Read(configurationProfile.Path);
            if (!variables.Remove(name))
            {
                Error.WriteLine($"Error : Variable not Found : {name}");
                return false;
            }

            TrakHoundConfigurationVariables.Save(configurationProfile.Path, variables);

            Out.WriteLine($"Removed Variable ({name}) from ({TrakHoundConfigurationVariables.GetPath(configurationProfile.Path)}).{(workspace == null ? " Restart the Instance to apply it" : null)}");
            return true;
        }


        private static ConfigurationCategory GetCategory(string category)
        {
            if (!string.IsNullOrEmpty(category) && _categories.TryGetValue(category, out var configurationCategory)) return configurationCategory;

            throw new CommandException($"Unknown Category : {category} (expected {string.Join(", ", _categories.Keys.OrderBy(o => o))})");
        }

        /// <summary>
        /// Returns null (with the error printed) if the Profile doesn't exist and create is false
        /// </summary>
        private TrakHoundConfigurationProfile OpenProfile(string profile, string workspace, string dataPath, string configurationPath, bool create, out List<string> errors)
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath, dataPath: dataPath, workspace: workspace);
            if (!create && !Directory.Exists(paths.ProfilePath))
            {
                Error.WriteLine($"Error : Configuration Profile not Found : ({paths.ProfilePath})");
                errors = null;
                return null;
            }

            // Encrypted Parameters use the Instance's key (in the Configuration directory), a Workspace's too
            TrakHoundSecrets.Initialize(paths.ConfigurationPath);
            var configurationProfile = new TrakHoundConfigurationProfile(paths.ProfileId, path: paths.ProfilePath, initializeSecrets: false);

            var profileErrors = new List<string>();
            configurationProfile.ErrorReceived += (sender, message) =>
            {
                profileErrors.Add(message);
                Error.WriteLine($"Error : {message}");
            };

            errors = profileErrors;
            return configurationProfile;
        }

        private ITrakHoundConfiguration Find(TrakHoundConfigurationProfile profile, ConfigurationCategory category, string id)
        {
            var configurations = category.Read(profile).Where(o => string.Equals(o.Id, id, StringComparison.Ordinal)).ToList();
            if (configurations.Count > 1)
            {
                Out.WriteLine($"Warning : Duplicate Configuration ({category.Name} : {id}) in {string.Join(", ", configurations.Select(o => $"({o.Path})"))}. Using ({configurations[0].Path})");
            }

            return configurations.FirstOrDefault();
        }

        private bool Save(TrakHoundConfigurationProfile profile, ITrakHoundConfiguration configuration, bool exists, List<string> errors)
        {
            // Errors reading other files in the Category were already reported and don't stop the Save
            var errorCount = errors.Count;

            profile.Add(configuration, true);
            if (errors.Count > errorCount) return false;

            Out.WriteLine($"{(exists ? "Updated" : "Added")} Configuration ({configuration.Category} : {configuration.Id}) in ({configuration.Path})");
            return true;
        }

        /// <summary>
        /// The checks the Admin Interface makes before it adds a Configuration
        /// </summary>
        private bool CanAdd(ConfigurationCategory category, string id)
        {
            if (category.Name == TrakHoundMcpServerConfiguration.ConfigurationCategory && TrakHoundMcpServerConfiguration.IsReservedId(id))
            {
                Error.WriteLine($"Error : \"{id}\" is used by the Instance for its own MCP Server. Choose another ID");
                return false;
            }

            return true;
        }

        private bool RemoveGroupMembers(TrakHoundConfigurationProfile profile, string groupId)
        {
            foreach (var category in _categories.Values)
            {
                var groupProperty = category.Type.GetProperty("GroupId");
                if (groupProperty?.PropertyType != typeof(string) || !groupProperty.CanWrite) continue;

                foreach (var member in category.Read(profile))
                {
                    var memberGroupId = (string)groupProperty.GetValue(member);
                    if (!string.Equals(memberGroupId?.Trim(), groupId, StringComparison.OrdinalIgnoreCase)) continue;

                    groupProperty.SetValue(member, null);
                    var errors = new List<string>();
                    profile.ErrorReceived += Collect;
                    try
                    {
                        profile.Add(member, true);
                    }
                    finally
                    {
                        profile.ErrorReceived -= Collect;
                    }
                    if (errors.Count > 0) return false;

                    Out.WriteLine($"Removed ({category.Name} : {member.Id}) from the Group");

                    void Collect(object sender, string message) => errors.Add(message);
                }
            }

            return true;
        }

        private static void SetId(ITrakHoundConfiguration configuration, string id)
        {
            configuration.GetType().GetProperty("Id").SetValue(configuration, id);
        }

        private static (string Name, string Value) SplitNameValue(string value, string option)
        {
            var index = value?.IndexOf('=') ?? -1;
            if (index < 1) throw new CommandException($"Invalid value for {option} : '{value}' (expected name=value)");

            return (value.Substring(0, index).Trim(), value.Substring(index + 1));
        }

        private static void SetProperty(ITrakHoundConfiguration configuration, string name, string value)
        {
            var property = GetSettableProperties(configuration.GetType()).FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
            if (property == null)
            {
                throw new CommandException($"Unknown Property : {name} (properties that can be set : {string.Join(", ", GetSettableProperties(configuration.GetType()).Select(o => o.Name.ToCamelCase()))})");
            }

            if (!SettingValue.IsSupported(property.PropertyType))
            {
                throw new CommandException($"The {property.Name.ToCamelCase()} Property can't be set with --property. Use 'trakhound config add' with a YAML file instead");
            }

            property.SetValue(configuration, SettingValue.Parse(property.PropertyType, value, property.Name.ToCamelCase()));
        }

        private static IEnumerable<PropertyInfo> GetSettableProperties(Type type)
        {
            return SettingValue.GetStoredProperties(type).Where(o => !_reservedProperties.Contains(o.Name));
        }

        private static string GetPropertyValue(ITrakHoundConfiguration configuration, string name)
        {
            return configuration.GetType().GetProperty(name)?.GetValue(configuration)?.ToString();
        }

        private void PrintTable(string[] headers, List<string[]> rows)
        {
            var widths = headers.Select((header, i) => Math.Max(header.Length, rows.Max(o => o[i]?.Length ?? 0))).ToArray();
            string Format(string[] values) => string.Join("  ", values.Select((value, i) => (value ?? "").PadRight(widths[i]))).TrimEnd();

            Out.WriteLine(Format(headers));
            Out.WriteLine(Format(widths.Select(o => new string('-', o)).ToArray()));
            foreach (var row in rows) Out.WriteLine(Format(row));
        }


        private class ConfigurationCategory
        {
            public string Name { get; init; }

            public Type Type { get; init; }

            public Func<TrakHoundConfigurationProfile, IEnumerable<ITrakHoundConfiguration>> Read { get; init; }


            public static ConfigurationCategory Create(string name)
            {
                return new ConfigurationCategory
                {
                    Name = name,
                    Type = TrakHoundConfigurationCategories.GetType(name),
                    // Files without an Id aren't loaded by the Instance (the Profile reports them)
                    Read = profile => TrakHoundConfigurationCategories.Read(profile, name).Where(o => !string.IsNullOrEmpty(o.Id))
                };
            }
        }
    }
}
