// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Instance.Security;
using TrakHound.Mcp;
using TrakHound.Security;

namespace TrakHound.Instance.Mcp
{
    /// <summary>
    /// The MCP Servers configured in the Profile (the "mcp" Configuration Category), each served at /_mcp/{id}. Registers the Security Resource
    /// of each one ("mcp:{id}"), so Security Profiles can cover it and a Request for an MCP Server that doesn't exist gets a 404
    /// </summary>
    public sealed class TrakHoundMcpServerManager : IDisposable
    {
        private readonly ITrakHoundConfigurationProfile _configurationProfile;
        private readonly ITrakHoundSecurityManager _securityManager;
        private readonly HashSet<string> _resourceIds = new(StringComparer.Ordinal);
        private readonly object _lock = new();


        public TrakHoundMcpServerManager(ITrakHoundConfigurationProfile configurationProfile, ITrakHoundSecurityManager securityManager)
        {
            _configurationProfile = configurationProfile;
            _securityManager = securityManager;

            if (_configurationProfile != null)
            {
                _configurationProfile.ConfigurationAdded += ConfigurationChanged;
                _configurationProfile.ConfigurationRemoved += ConfigurationChanged;
            }

            UpdateResources();
        }

        public void Dispose()
        {
            if (_configurationProfile != null)
            {
                _configurationProfile.ConfigurationAdded -= ConfigurationChanged;
                _configurationProfile.ConfigurationRemoved -= ConfigurationChanged;
            }
        }


        /// <summary>
        /// The MCP Servers in the Profile
        /// </summary>
        public IEnumerable<TrakHoundMcpServerConfiguration> GetServers()
        {
            return _configurationProfile?.Get<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory)?
                .Where(o => !string.IsNullOrEmpty(o.Id)).OrderBy(o => o.Id, StringComparer.OrdinalIgnoreCase).ToList() ?? new List<TrakHoundMcpServerConfiguration>();
        }

        /// <summary>
        /// The MCP Server with the ID (null when there is none). A Request's ID is matched exactly, then ignoring case, since it comes from a URL
        /// </summary>
        public TrakHoundMcpServerConfiguration GetServer(string mcpServerId)
        {
            if (string.IsNullOrEmpty(mcpServerId)) return null;

            var servers = GetServers();
            return servers.FirstOrDefault(o => o.Id == mcpServerId) ?? servers.FirstOrDefault(o => string.Equals(o.Id, mcpServerId, StringComparison.OrdinalIgnoreCase));
        }


        private void ConfigurationChanged(object sender, ITrakHoundConfiguration configuration)
        {
            if (configuration?.Category == TrakHoundMcpServerConfiguration.ConfigurationCategory) UpdateResources();
        }

        // Registers a Resource for each MCP Server, and removes the Resources of the ones that were removed
        private void UpdateResources()
        {
            if (_securityManager == null) return;

            lock (_lock)
            {
                var resourceIds = GetServers().Select(o => TrakHoundMcpServerConfiguration.GetResourceId(o.Id)).ToHashSet(StringComparer.Ordinal);

                foreach (var resourceId in _resourceIds.Where(o => !resourceIds.Contains(o)).ToList())
                {
                    _securityManager.RemoveResource(resourceId);
                    _resourceIds.Remove(resourceId);
                }

                foreach (var resourceId in resourceIds)
                {
                    _securityManager.AddResource(TrakHoundIdentityResourceType.System, resourceId, new[] { TrakHoundSystemSecurity.ReadPermission, TrakHoundSystemSecurity.WritePermission });
                    _resourceIds.Add(resourceId);
                }
            }
        }
    }
}
