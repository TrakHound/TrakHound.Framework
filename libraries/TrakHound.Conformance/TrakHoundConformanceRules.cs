// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// The Rules a Package is checked against. Rule IDs are never reused : a Rule that is removed leaves its ID unused
    /// </summary>
    public static class TrakHoundConformanceRules
    {
        /// <summary>
        /// Raised when a Rule is added, removed or changed, so results from older Rules are checked again
        /// </summary>
        public const int Version = 1;

        // Package Categories
        private const string Api = "api";
        private const string App = "app";
        private const string Service = "service";
        private const string Worker = "worker";
        private const string Identity = "identity";

        // Capabilities a Package can declare
        public const string FileSystemCapability = "file-system";
        public const string NetworkCapability = "network";
        public const string ListenCapability = "listen";
        public const string ProcessesCapability = "processes";
        public const string NativeCodeCapability = "native-code";
        public const string DynamicCodeCapability = "dynamic-code";
        public const string EnvironmentCapability = "environment";
        public const string RegistryCapability = "registry";

        /// <summary>
        /// Every Capability a Package can declare
        /// </summary>
        public static readonly string[] Capabilities = new[] { FileSystemCapability, NetworkCapability, ListenCapability, ProcessesCapability, NativeCodeCapability, DynamicCodeCapability, EnvironmentCapability, RegistryCapability };

        // Manifest and bundled assembly Rules are checked by the scanner itself (they're about the Package, not its code)
        public const string DeclaredNotUsedId = "TH8001";
        public const string ExceptionNotUsedId = "TH8002";
        public const string BundledAssembliesId = "TH9001";
        public const string BundledNativeLibrariesId = "TH9002";
        public const string HostAssemblyCopyId = "TH9003";
        public const string UnknownOriginId = "TH9004";

        // Checked by Inspect (and by its own check in the analyzer)
        public const string UndescribedApiEndpointsId = "TH7001";


        public static readonly IReadOnlyList<TrakHoundConformanceRule> All = new List<TrakHoundConformanceRule>
        {
            // 1 : Hosting

            new TrakHoundConformanceRule
            {
                Id = "TH1001",
                Title = "Hosts its own web server",
                Description = "The Instance serves every Api and App, with its security, routing and logging",
                Fix = "Put endpoints in an Api (or pages in an App), served by the Instance",
                Severity = TrakHoundConformanceSeverity.Error,
                Assemblies = new[] { "Microsoft.AspNetCore.Server.Kestrel*", "Microsoft.AspNetCore.Server.HttpSys", "Microsoft.AspNetCore.Server.IIS*" },
                Types = new[] { "Microsoft.AspNetCore.Builder.WebApplication", "Microsoft.AspNetCore.WebHost", "Microsoft.AspNetCore.Hosting.WebHostBuilder", "System.Net.HttpListener" },
                Members = new[] { "Microsoft.AspNetCore.Hosting.HostingAbstractionsWebHostBuilderExtensions::UseUrls", "Microsoft.Extensions.Hosting.GenericHostBuilderExtensions::ConfigureWebHostDefaults", "Microsoft.Extensions.Hosting.GenericHostWebHostBuilderExtensions::ConfigureWebHost" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH1002",
                Title = "Listens on a port",
                Description = "A port the Package opens is outside the Instance's security and isn't visible to an admin",
                Fix = "Receive requests through an Api. Declare 'listen' if a device or protocol requires it",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Service },
                Capability = ListenCapability,
                Types = new[] { "System.Net.Sockets.TcpListener" },
                Members = new[] { "System.Net.Sockets.Socket::Listen" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH1003",
                Title = "Hosts its own gRPC or SignalR server",
                Description = "The Instance serves the Package's streams (WebSocket and Server-Sent Events) through its Api",
                Fix = "Use an Api Stream endpoint ([ApiStream])",
                Severity = TrakHoundConformanceSeverity.Error,
                Assemblies = new[] { "Grpc.AspNetCore*", "Microsoft.AspNetCore.SignalR*" },
                Members = new[] { "Microsoft.AspNetCore.Builder.HubEndpointRouteBuilderExtensions::MapHub", "Microsoft.AspNetCore.Builder.GrpcEndpointRouteBuilderExtensions::MapGrpcService" }
            },

            // 2 : Files

            new TrakHoundConformanceRule
            {
                Id = "TH2001",
                Title = "Reads or writes files outside its Volume",
                Description = "Files outside the Package's Volume aren't backed up, moved or limited with the Instance",
                Fix = "Use the Package's Volume. Declare 'file-system' if a system it connects to requires files (ex. a drop folder)",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = FileSystemCapability,
                Types = new[] { "System.IO.File", "System.IO.Directory", "System.IO.FileInfo", "System.IO.DirectoryInfo", "System.IO.FileStream", "System.IO.DriveInfo", "System.IO.FileSystemWatcher" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH2002",
                Title = "Uses paths on the machine",
                Description = "Temp, user and application folders differ between machines, services and containers",
                Fix = "Use the Package's Volume. Declare 'file-system' if a system it connects to requires it",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = FileSystemCapability,
                Members = new[] { "System.IO.Path::GetTempPath", "System.IO.Path::GetTempFileName", "System.Environment::GetFolderPath", "System.AppContext::get_BaseDirectory", "System.Environment::get_CurrentDirectory", "System.Environment::set_CurrentDirectory" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH2003",
                Title = "Reads its own configuration files",
                Description = "An admin configures Packages through the Instance's Configurations, which are scriptable and versioned",
                Fix = "Use the module's Configuration (and Configuration Parameters)",
                Severity = TrakHoundConformanceSeverity.Warning,
                Types = new[] { "Microsoft.Extensions.Configuration.ConfigurationBuilder" },
                Members = new[] { "Microsoft.Extensions.Configuration.JsonConfigurationExtensions::AddJsonFile", "Microsoft.Extensions.Configuration.XmlConfigurationExtensions::AddXmlFile", "Microsoft.Extensions.Configuration.IniConfigurationExtensions::AddIniFile" }
            },

            // 3 : Connections

            new TrakHoundConformanceRule
            {
                Id = "TH3001",
                Title = "Opens its own database connections",
                Description = "Services own the connections, so an admin can see, secure and change them in one place",
                Fix = "Use a Table or Entity Service through the Client. Add an exception if a system can only be reached through its own database",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Service },
                Assemblies = new[] { "Microsoft.Data.SqlClient", "System.Data.SqlClient", "Npgsql*", "MySqlConnector", "MySql.Data", "Microsoft.Data.Sqlite", "System.Data.SQLite", "MongoDB.Driver*", "Dapper", "Microsoft.EntityFrameworkCore*", "Oracle.ManagedDataAccess*", "System.Data.Odbc", "System.Data.OleDb" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH3002",
                Title = "Opens its own message broker connections",
                Description = "Services own the connections, so an admin can see, secure and change them in one place",
                Fix = "Use a Message Queue Service through the Client",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Service },
                Assemblies = new[] { "MQTTnet*", "RabbitMQ.Client", "Confluent.Kafka", "StackExchange.Redis", "NATS.Client*", "NATS.Net" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH3003",
                Title = "Opens its own time series connections",
                Description = "Services own the connections, so an admin can see, secure and change them in one place",
                Fix = "Use a Time Series Service through the Client",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Service },
                Assemblies = new[] { "InfluxDB.Client*", "InfluxDB3.Client" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH3004",
                Title = "Has connection strings in its code",
                Description = "A connection string in code can't be changed or secured by an admin",
                Fix = "Use a Service, or a Configuration Parameter",
                Severity = TrakHoundConformanceSeverity.Warning,
                ExcludedCategories = new[] { Service },
                Strings = new[] { @"(?i)\b(server|host|data source)\s*=\s*[^;]+;", @"(?i)\b(mongodb(\+srv)?|amqps?|mqtts?|rediss?|postgres(ql)?)://" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH3005",
                Title = "Makes its own network connections",
                Description = "Connections made outside the Client aren't limited by Zones",
                Fix = "Use a Service or an Api through the Client. Declare 'network' if it talks to a device or system directly",
                Severity = TrakHoundConformanceSeverity.Warning,
                ExcludedCategories = new[] { Service },
                Capability = NetworkCapability,
                Types = new[] { "System.Net.Http.HttpClient", "System.Net.Http.HttpClientHandler", "System.Net.Http.SocketsHttpHandler", "System.Net.WebClient", "System.Net.WebRequest", "System.Net.HttpWebRequest", "System.Net.Sockets.Socket", "System.Net.Sockets.TcpClient", "System.Net.Sockets.UdpClient", "System.Net.WebSockets.ClientWebSocket", "System.Net.Dns" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH3006",
                Title = "Calls the Instance over HTTP",
                Description = "Calls through the Client are secured, limited by Zones and work wherever the module runs",
                Fix = "Use the Client (ITrakHoundClient)",
                Severity = TrakHoundConformanceSeverity.Info,
                MethodTypes = new[] { "System.Net.Http.HttpClient", "System.Net.Http.HttpRequestMessage" },
                MethodStrings = new[] { @"(?i)/_api\b", @"(?i)/_system\b", @"(?i)localhost:\d+" }
            },

            // 4 : Security

            new TrakHoundConformanceRule
            {
                Id = "TH4001",
                Title = "Has its own authentication",
                Description = "The Instance signs users in and checks their permissions for every Api and App",
                Fix = "Use the Instance's security (an Identity Provider Package for a new sign-in method)",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Identity },
                Assemblies = new[] { "Microsoft.AspNetCore.Authentication.JwtBearer", "Microsoft.AspNetCore.Authentication.Cookies", "Microsoft.AspNetCore.Authentication.OpenIdConnect", "Microsoft.AspNetCore.Identity*", "System.IdentityModel.Tokens.Jwt", "Microsoft.IdentityModel.Tokens" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH4002",
                Title = "Handles passwords",
                Description = "Passwords belong to the Instance's security or an Identity Provider, never to a module",
                Fix = "Use the Instance's security (an Identity Provider Package for a new sign-in method)",
                Severity = TrakHoundConformanceSeverity.Error,
                ExcludedCategories = new[] { Identity },
                Assemblies = new[] { "BCrypt.Net*" },
                Types = new[] { "System.Security.Cryptography.Rfc2898DeriveBytes", "Microsoft.AspNetCore.Cryptography.KeyDerivation.KeyDerivation", "Microsoft.AspNetCore.Identity.PasswordHasher`1" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH4003",
                Title = "Reads the Authorization header",
                Description = "The Instance checks the caller before an Api endpoint runs",
                Fix = "Use the Instance's security",
                Severity = TrakHoundConformanceSeverity.Info,
                ExcludedCategories = new[] { Identity },
                MethodTypes = new[] { "Microsoft.AspNetCore.Http.HttpRequest", "Microsoft.AspNetCore.Http.IHeaderDictionary" },
                MethodStrings = new[] { "^Authorization$" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH4004",
                Title = "Has secrets in its code",
                Description = "A key in code is shipped to everyone who installs the Package",
                Fix = "Use a Configuration Parameter, set by an admin",
                Severity = TrakHoundConformanceSeverity.Error,
                Strings = new[] { @"\bsk-[A-Za-z0-9_\-]{20,}", @"\bAKIA[0-9A-Z]{16}\b", @"-----BEGIN [A-Z ]*PRIVATE KEY-----" }
            },

            // 5 : Runtime

            new TrakHoundConformanceRule
            {
                Id = "TH5001",
                Title = "Starts or controls processes",
                Description = "A process the Package starts runs outside the Instance and isn't stopped with it",
                Fix = "Use a Worker or Function. Declare 'processes' if a system it connects to requires it",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = ProcessesCapability,
                Types = new[] { "System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5002",
                Title = "Ends the process",
                Description = "Ending the process stops the Instance and every other module in it",
                Fix = "Throw, or return an error, and let the Instance handle it",
                Severity = TrakHoundConformanceSeverity.Error,
                Members = new[] { "System.Environment::Exit", "System.Environment::FailFast" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5003",
                Title = "Writes to the console",
                Description = "Console output isn't kept or shown in the Instance's logs",
                Fix = "Use the module's Logger",
                Severity = TrakHoundConformanceSeverity.Info,
                Members = new[] { "System.Console::Write", "System.Console::WriteLine" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5004",
                Title = "Starts its own threads or timers",
                Description = "The Instance starts, stops and schedules Workers and Scheduled Tasks",
                Fix = "Use a Worker, or a Scheduled Task",
                Severity = TrakHoundConformanceSeverity.Info,
                ExcludedCategories = new[] { Worker },
                Members = new[] { "System.Threading.Thread::.ctor", "System.Threading.Timer::.ctor", "System.Threading.ThreadPool::QueueUserWorkItem" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5005",
                Title = "Calls native code",
                Description = "Native code runs outside .NET's checks and is specific to an operating system",
                Fix = "Use a .NET library. Declare 'native-code' if a device or vendor library requires it",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = NativeCodeCapability,
                NativeMethods = true,
                Types = new[] { "System.Runtime.InteropServices.NativeLibrary" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5006",
                Title = "Loads other assemblies at runtime",
                Description = "Code loaded at runtime isn't in the Package, so it isn't signed or checked",
                Fix = "Reference the assembly, so it's built into the Package. Declare 'dynamic-code' if it can't be",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = DynamicCodeCapability,
                Types = new[] { "System.Runtime.Loader.AssemblyLoadContext" },
                Members = new[] { "System.Reflection.Assembly::Load", "System.Reflection.Assembly::LoadFrom", "System.Reflection.Assembly::LoadFile", "System.Reflection.Assembly::UnsafeLoadFrom" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5007",
                Title = "Reads or sets environment variables",
                Description = "Environment variables differ between machines and aren't visible to an admin",
                Fix = "Use a Configuration Parameter. Declare 'environment' if it's required",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = EnvironmentCapability,
                Members = new[] { "System.Environment::GetEnvironmentVariable", "System.Environment::GetEnvironmentVariables", "System.Environment::SetEnvironmentVariable" }
            },
            new TrakHoundConformanceRule
            {
                Id = "TH5008",
                Title = "Reads or writes the Windows Registry",
                Description = "The Registry is Windows only and outside the Package's Volume",
                Fix = "Use the Package's Volume or a Configuration. Declare 'registry' if a system it connects to requires it",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = RegistryCapability,
                Types = new[] { "Microsoft.Win32.Registry", "Microsoft.Win32.RegistryKey" }
            },

            // 6 : Apps

            new TrakHoundConformanceRule
            {
                Id = "TH6001",
                Title = "Uses NavigationManager's base URI",
                Description = "On an Instance it's the Instance's root, not the App's route, so links built from it break there (reading the Instance's URL is fine, so this is Info)",
                Fix = "Build links with GetPath(), and absolute links with ToAbsoluteUri(GetPath(...))",
                Severity = TrakHoundConformanceSeverity.Info,
                Categories = new[] { App },
                Members = new[] { "Microsoft.AspNetCore.Components.NavigationManager::get_BaseUri", "Microsoft.AspNetCore.Components.NavigationManager::ToAbsoluteUri" }
            },

            // 7 : Apis

            new TrakHoundConformanceRule
            {
                Id = UndescribedApiEndpointsId,
                Title = "Has undescribed Api endpoints",
                Description = "Descriptions are shown in the Api Information, the OpenAPI Document and to AI agents (MCP)",
                Fix = "Give each endpoint and parameter a Description, and an [ApiResponse] for each status code it returns",
                Severity = TrakHoundConformanceSeverity.Warning,
                Categories = new[] { Api },
#if !TRAKHOUND_ANALYZER
                Inspect = info => info.UndescribedApiEndpoints
#endif
            },

            // 8 : Manifest

            new TrakHoundConformanceRule
            {
                Id = DeclaredNotUsedId,
                Title = "Declares a capability it doesn't use",
                Description = "A declaration that the code doesn't need tells an admin the Package does more than it does",
                Fix = "Remove the declaration",
                Severity = TrakHoundConformanceSeverity.Info
            },
            new TrakHoundConformanceRule
            {
                Id = ExceptionNotUsedId,
                Title = "Has an exception for a rule it doesn't break",
                Description = "An exception left after the code changed (or a mistyped rule ID) tells an admin the Package breaks a rule it doesn't",
                Fix = "Remove the exception",
                Severity = TrakHoundConformanceSeverity.Info
            },

            // 9 : Bundled assemblies (checked by the scanner, listed here for their text)

            new TrakHoundConformanceRule
            {
                Id = BundledAssembliesId,
                Title = "Bundles third-party assemblies",
                Description = "The assemblies the Package brings with it, shown so an admin knows what they install",
                Fix = "Nothing to fix : this is a list",
                Severity = TrakHoundConformanceSeverity.Info
            },
            new TrakHoundConformanceRule
            {
                Id = BundledNativeLibrariesId,
                Title = "Bundles native libraries",
                Description = "Native libraries run outside .NET's checks and are specific to an operating system",
                Fix = "Use a .NET library. Declare 'native-code' if a device or vendor library requires it",
                Severity = TrakHoundConformanceSeverity.Warning,
                Capability = NativeCodeCapability
            },
            new TrakHoundConformanceRule
            {
                Id = HostAssemblyCopyId,
                Title = "Ships its own copy of an Instance assembly",
                Description = "The Package's copy is loaded instead of the Instance's, so types shared with the Instance don't match and the module may fail to load",
                Fix = "Reference the Instance's version, and don't copy it into the Package",
                Severity = TrakHoundConformanceSeverity.Warning
            },
            new TrakHoundConformanceRule
            {
                Id = UnknownOriginId,
                Title = "Bundles assemblies of unknown origin",
                Description = "An assembly that isn't from the Package's projects or NuGet can't be traced to a version or a license",
                Fix = "Reference it from NuGet. Add an exception if it's a vendor SDK that isn't published there",
                Severity = TrakHoundConformanceSeverity.Warning
            }
        };


        /// <summary>
        /// The Rule with the ID, or null
        /// </summary>
        public static TrakHoundConformanceRule Get(string id) => All.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// What's wrong with a Package's declarations (its Capabilities and Exceptions), so packing can refuse them : each needs a reason,
        /// since the reason is what an admin reads, and must name a known Capability or Rule. Empty when they're valid
        /// </summary>
        public static List<string> ValidateDeclarations(IReadOnlyDictionary<string, string> capabilities, IReadOnlyDictionary<string, string> exceptions)
        {
            var errors = new List<string>();

            if (capabilities != null)
            {
                foreach (var capability in capabilities)
                {
                    if (!Capabilities.Contains(capability.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        errors.Add($"'{capability.Key}' in capabilities isn't a capability (one of {string.Join(", ", Capabilities)})");
                    }
                    else if (string.IsNullOrWhiteSpace(capability.Value))
                    {
                        errors.Add($"The '{capability.Key}' capability has no reason : say what the Package uses it for");
                    }
                }
            }

            if (exceptions != null)
            {
                foreach (var exception in exceptions)
                {
                    if (Get(exception.Key) == null)
                    {
                        errors.Add($"'{exception.Key}' in conformance.exceptions isn't a rule ID (ex. TH1002)");
                    }
                    else if (string.IsNullOrWhiteSpace(exception.Value))
                    {
                        errors.Add($"The {exception.Key} exception has no reason : say why the Package breaks the rule (ex. the system it has to work with)");
                    }
                }
            }

            return errors;
        }
    }
}
