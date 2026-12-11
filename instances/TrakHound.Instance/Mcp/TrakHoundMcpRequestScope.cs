// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using ModelContextProtocol.Protocol;
using TrakHound.Instance.Http;
using TrakHound.Instances;
using TrakHound.Mcp;
using TrakHound.Security;

namespace TrakHound.Instance.Mcp
{
    /// <summary>
    /// Which MCP Server a Request is for : the Instance's own (/_mcp, every Tool the caller can use) or a configured one (/_mcp/{id}, only the
    /// Tools of the Apis it lists)
    /// </summary>
    public sealed class TrakHoundMcpRequestScope
    {
        private static readonly TrakHoundMcpRequestScope _instanceScope = new TrakHoundMcpRequestScope(null, null, null, null);

        private readonly ITrakHoundInstance _instance;


        /// <summary>
        /// The ID in the path, when the Request is for a configured MCP Server (even one that doesn't exist)
        /// </summary>
        public string ServerId { get; }

        /// <summary>
        /// The configured MCP Server (null for the Instance's own, or when the ID in the path isn't configured or is disabled)
        /// </summary>
        public TrakHoundMcpServerConfiguration Server { get; }

        /// <summary>
        /// Whether the Request is for a configured MCP Server. A missing one is still one, so it serves nothing rather than the Instance's Tools
        /// </summary>
        public bool IsServer => ServerId != null;

        /// <summary>
        /// The configured MCP Server's Security Resource (mcp:{id})
        /// </summary>
        public string ResourceId => Server != null ? TrakHoundMcpServerConfiguration.GetResourceId(Server.Id) : null;

        public ITrakHoundSecurityManager SecurityManager { get; }


        private TrakHoundMcpRequestScope(ITrakHoundInstance instance, string serverId, TrakHoundMcpServerConfiguration server, ITrakHoundSecurityManager securityManager)
        {
            _instance = instance;
            ServerId = serverId;
            Server = server;
            SecurityManager = securityManager;
        }


        public static TrakHoundMcpRequestScope Get(ITrakHoundInstance instance, IServiceProvider services)
        {
            return Get(instance, services?.GetService<IHttpContextAccessor>()?.HttpContext);
        }

        public static TrakHoundMcpRequestScope Get(ITrakHoundInstance instance, HttpContext httpContext)
        {
            if (httpContext == null) return _instanceScope;

            var serverId = TrakHoundInstanceRoutes.GetMcpServerId(httpContext.Request.Path);
            if (serverId == null) return _instanceScope;

            var server = instance?.McpServers?.GetServer(serverId);
            if (server != null && !server.Enabled) server = null;

            return new TrakHoundMcpRequestScope(instance, serverId, server, instance?.SecurityManager);
        }


        /// <summary>
        /// Whether the configured MCP Server serves the Tool (always false for a missing one)
        /// </summary>
        public bool Serves(TrakHoundMcpApiEndpointTool tool)
        {
            if (Server == null || tool == null) return false;
            return Server.IsToolIncluded(tool.ApiId, tool.PackageId, tool.PatternMethod, tool.RelativeRoute, tool.ReadOnly);
        }

        /// <summary>
        /// Whether the configured MCP Server serves the Tools of the Api (its OpenAPI Document is then a Resource)
        /// </summary>
        public bool ServesApi(string apiId, string packageId)
        {
            return Server != null && Server.GetApiEntries(apiId, packageId).Any();
        }

        /// <summary>
        /// Authorizes the caller for a Tool's Api Endpoint. On the Instance's own MCP Server (and a configured one's Tools of Apis that aren't
        /// served over HTTP) it's the Request's Security Context, so an Endpoint that no Profile covers can only be used from the same machine.
        /// A configured MCP Server's caller was already let in through its own protected Resource (mcp:{id}), so the Endpoints of Apis served
        /// over HTTP are authorized exactly like HTTP Requests to them : one that no Profile covers is public, as it is over HTTP
        /// </summary>
        public TrakHoundAuthorizationResult AuthorizeEndpoint(TrakHoundSecurityContext securityContext, TrakHoundMcpApiEndpointTool tool)
        {
            if (securityContext == null || tool == null) return TrakHoundAuthorizationResult.Forbidden("The caller could not be identified");

            if (IsServer && SecurityManager != null && IsServedOverHttp(tool.ApiId))
            {
                return SecurityManager.Authorize(securityContext.Identity, tool.ResourceId);
            }

            return securityContext.Authorize(tool.ResourceId);
        }

        /// <summary>
        /// Whether an Api is served over HTTP (by the Instance, and by its Configuration). One that isn't can still be called within the
        /// Instance, including by MCP Tools, but isn't public just because no Profile covers its Endpoints
        /// </summary>
        public bool IsServedOverHttp(string apiId)
        {
            if (_instance?.Configuration?.ApiHttpEnabled != true || string.IsNullOrEmpty(apiId)) return false;

            var configuration = _instance.ConfigurationProfile?.Get<TrakHound.Api.TrakHoundApiConfiguration>(TrakHound.Api.TrakHoundApiConfiguration.ConfigurationCategory, apiId);
            return configuration != null && configuration.HttpEnabled;
        }

        public Implementation CreateServerInfo(string version)
        {
            var id = Server?.Id ?? ServerId;
            return new Implementation
            {
                Name = $"trakhound-{id}",
                Title = !string.IsNullOrWhiteSpace(Server?.Name) ? Server.Name.Trim() : id,
                Version = version ?? "0.0.0"
            };
        }

        public string CreateInstructions()
        {
            var instructions = !string.IsNullOrWhiteSpace(Server?.Instructions) ? Server.Instructions.Trim() : Server?.Description?.Trim();
            var standard = "The Tools call the Endpoints of Apis on a TrakHound Instance, and their names start with the Api's route. " +
                "Each Api's OpenAPI Document is a resource (trakhound://apis/<apiId>/openapi).";

            return string.IsNullOrEmpty(instructions) ? standard : $"{instructions}\n\n{standard}";
        }
    }
}
