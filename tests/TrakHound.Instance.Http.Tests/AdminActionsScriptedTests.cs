// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using System.Reflection;
using TrakHound.CommandLine;
using TrakHound.Instance.Security;

namespace TrakHound.Instance.Http.Tests
{
    /// <summary>
    /// Everything the Admin Interface changes can also be scripted : each Admin Resource lists the trakhound commands and System API routes
    /// that make its changes. A new Admin Resource fails here until it's added to the table (with a command or route that exists), so an
    /// Admin action doesn't end up UI only by accident. Installation Guide section 6.5 lists the commands
    /// </summary>
    public class AdminActionsScriptedTests
    {
        /// <summary>
        /// Admin Resource => what scripts its changes : "trakhound [group] [command]" or "[METHOD] [route]" on the System API
        /// </summary>
        private static readonly Dictionary<string, string[]> _scripted = new Dictionary<string, string[]>
        {
            [TrakHoundAdminSecurity.Instance] = new[] { "trakhound start", "trakhound stop", "trakhound restart", "POST _instances/restart" },
            [TrakHoundAdminSecurity.Modules] = new[] { "POST _functions/run", "POST _functions/runs/{runId}/cancel", "PUT _workers/{workerId}/start", "PUT _workers/{workerId}/stop" },
            [TrakHoundAdminSecurity.Services] = new[] { "PUT _services/key-values/publish" },
            [TrakHoundAdminSecurity.Volumes] = new[] { "POST _volumes/file/upload", "DELETE _volumes/file", "DELETE _volumes/directory" },
            [TrakHoundAdminSecurity.Logs] = new[] { "GET _logs/query", "trakhound logs maintenance", "POST _logs/maintenance" },
            [TrakHoundAdminSecurity.Packages] = new[] { "trakhound packages install", "trakhound packages uninstall", "trakhound packages revert", "trakhound packages clean" },
            [TrakHoundAdminSecurity.PackageSources] = new[] { "trakhound sources add", "trakhound sources set", "trakhound sources remove" },
            [TrakHoundAdminSecurity.AppConfigurations] = ConfigCommands.Concat(new[] { "trakhound app-extensions add", "trakhound app-extensions enable", "trakhound app-extensions disable", "trakhound app-extensions remove" }).ToArray(),
            [TrakHoundAdminSecurity.ApiConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.FunctionConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.WorkerConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.ServiceConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.RouterConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.GroupConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.McpServerConfigurations] = ConfigCommands,
            [TrakHoundAdminSecurity.IdentityProviders] = ConfigCommands.Append("trakhound packages install").ToArray(),
            [TrakHoundAdminSecurity.Zones] = ConfigCommands,
            [TrakHoundAdminSecurity.Variables] = new[] { "trakhound config set-variable", "trakhound config remove-variable" },
            [TrakHoundAdminSecurity.Settings] = new[] { "trakhound settings set", "trakhound logs set" },
            [TrakHoundAdminSecurity.Deployments] = new[] { "trakhound deployments install", "trakhound deployments export", "trakhound deployments restore", "trakhound deployments remove-backup", "trakhound workspaces create", "trakhound workspaces export" },
            [TrakHoundAdminSecurity.SecurityProfiles] = new[] { "trakhound security profiles add", "trakhound security profiles remove" },
            [TrakHoundAdminSecurity.InstanceSecurityProfiles] = new[] { "trakhound security profiles add", "trakhound security profiles remove" },
            [TrakHoundAdminSecurity.Users] = new[] { "trakhound users add", "trakhound users set", "trakhound users password", "trakhound users remove", "trakhound users settings" },
            [TrakHoundAdminSecurity.ApiKeys] = new[] { "trakhound api-keys add", "trakhound api-keys revoke" },
            [TrakHoundAdminSecurity.TrustedPublishers] = new[] { "trakhound trust add", "trakhound trust remove", "trakhound trust clear-pinned-key" },
            [TrakHoundAdminSecurity.Audit] = new[] { "GET _instances/audit" }, // Read only
            [TrakHoundAdminSecurity.Licenses] = new[] { "trakhound licenses add", "trakhound licenses import", "trakhound licenses remove", "trakhound licenses renew", "trakhound licenses assign", "trakhound licenses unassign" },
            [TrakHoundAdminSecurity.Admins] = new[] { "trakhound set-admin", "trakhound admins add", "trakhound admins set", "trakhound admins remove", "trakhound admin-roles add", "trakhound admin-roles remove" },
        };

        private static string[] ConfigCommands => new[] { "trakhound config add", "trakhound config set", "trakhound config remove" };


        private static Assembly InstanceAssembly => typeof(TrakHoundAuthenticationMiddleware).Assembly;

        /// <summary>
        /// Every command of the trakhound program, as it's typed (ex. "trakhound security profiles add")
        /// </summary>
        private static HashSet<string> GetCommands()
        {
            var commands = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in InstanceAssembly.GetTypes())
            {
                var group = type.GetCustomAttribute<CommandGroupAttribute>();
                if (group == null) continue;

                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    var command = method.GetCustomAttribute<CommandAttribute>();
                    if (command != null) commands.Add(string.Join(" ", new[] { "trakhound", group.Name, command.Name }.Where(o => !string.IsNullOrEmpty(o))));
                }
            }
            return commands;
        }

        /// <summary>
        /// Every System API route, as "[METHOD] [route]" (ex. "POST _instances/restart")
        /// </summary>
        private static HashSet<string> GetRoutes()
        {
            var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var controller in InstanceAssembly.GetTypes().Where(o => typeof(ControllerBase).IsAssignableFrom(o) && !o.IsAbstract))
            {
                var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;
                foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    foreach (var http in action.GetCustomAttributes<HttpMethodAttribute>())
                    {
                        var template = string.IsNullOrEmpty(prefix) ? http.Template : string.IsNullOrEmpty(http.Template) ? prefix : $"{prefix}/{http.Template}";
                        foreach (var method in http.HttpMethods) routes.Add($"{method} {template}");
                    }
                }
            }
            return routes;
        }


        [Fact]
        public void EveryAdminResource_IsScripted()
        {
            var missing = TrakHoundAdminSecurity.Resources.Select(o => o.Id).Where(o => !_scripted.ContainsKey(o)).ToList();
            Assert.True(missing.Count == 0, $"Add these Admin Resources to the table, with the commands or System API routes that make their changes : {string.Join(", ", missing)}");
        }

        [Fact]
        public void Table_HasNoUnknownResources()
        {
            var resources = TrakHoundAdminSecurity.Resources.Select(o => o.Id).ToHashSet();
            Assert.All(_scripted.Keys, o => Assert.Contains(o, resources));
        }

        [Fact]
        public void ScriptedCommandsAndRoutes_Exist()
        {
            var commands = GetCommands();
            var routes = GetRoutes();

            var missing = _scripted.SelectMany(o => o.Value.Select(v => (Resource: o.Key, Path: v)))
                .Where(o => o.Path.StartsWith("trakhound") ? !commands.Contains(o.Path) : !routes.Contains(o.Path))
                .Select(o => $"{o.Resource} : {o.Path}")
                .ToList();

            Assert.True(missing.Count == 0, $"Not found : {string.Join(", ", missing)}");
        }
    }
}
