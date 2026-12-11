// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Reflection;
using TrakHound.Instance.Security;

namespace TrakHound.Instance.Http.Tests
{
    /// <summary>
    /// The Control Token the Instance writes for the trakhound commands (start, stop, restart, logs maintenance) is only accepted with the
    /// Token it last wrote, from the same machine, and by the Actions marked for it
    /// </summary>
    public class InstanceControlTests : IDisposable
    {
        private readonly string _profilePath = Path.Combine(Path.GetTempPath(), $"th-control-{Guid.NewGuid():N}");


        public void Dispose()
        {
            try { Directory.Delete(_profilePath, true); } catch { }
        }

        private static HttpContext CreateContext(string token, IPAddress remoteAddress)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = remoteAddress;
            context.Connection.LocalIpAddress = IPAddress.Parse("10.0.0.10");
            if (token != null) context.Request.Headers[TrakHoundInstanceControl.Header] = token;
            return context;
        }


        [Fact]
        public void Write_SavesUrlAndToken()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            Assert.True(control.Write("http://127.0.0.1:8472/"));

            var file = TrakHoundInstanceControl.Read(_profilePath);
            Assert.NotNull(file);
            Assert.Equal("http://127.0.0.1:8472/", file.Url);
            Assert.StartsWith("thc_", file.Token);
        }

        [Fact]
        public void Token_IsAcceptedFromSameMachine()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            control.Write("http://127.0.0.1:8472/");
            var token = TrakHoundInstanceControl.Read(_profilePath).Token;

            Assert.True(control.IsAuthorized(CreateContext(token, IPAddress.Loopback)));
            Assert.True(control.IsAuthorized(CreateContext(token, IPAddress.Parse("10.0.0.10")))); // The Instance's own address
        }

        [Fact]
        public void Token_IsRefusedFromAnotherMachine()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            control.Write("http://127.0.0.1:8472/");
            var token = TrakHoundInstanceControl.Read(_profilePath).Token;

            Assert.False(control.IsAuthorized(CreateContext(token, IPAddress.Parse("10.0.0.20"))));
        }

        [Fact]
        public void WrongOrMissingToken_IsRefused()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            control.Write("http://127.0.0.1:8472/");

            Assert.False(control.IsAuthorized(CreateContext("thc_wrong", IPAddress.Loopback)));
            Assert.False(control.IsAuthorized(CreateContext(null, IPAddress.Loopback)));
            Assert.False(TrakHoundInstanceControl.HasToken(CreateContext(null, IPAddress.Loopback)));
        }

        [Fact]
        public void NewWrite_ReplacesTheToken()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            control.Write("http://127.0.0.1:8472/");
            var oldToken = TrakHoundInstanceControl.Read(_profilePath).Token;

            control.Write("http://127.0.0.1:8472/");
            var newToken = TrakHoundInstanceControl.Read(_profilePath).Token;

            Assert.NotEqual(oldToken, newToken);
            Assert.False(control.IsAuthorized(CreateContext(oldToken, IPAddress.Loopback)));
            Assert.True(control.IsAuthorized(CreateContext(newToken, IPAddress.Loopback)));
        }

        [Fact]
        public void TokenIsRefused_BeforeWriteAndAfterDelete()
        {
            var control = new TrakHoundInstanceControl(_profilePath);
            Assert.False(control.IsAuthorized(CreateContext("thc_anything", IPAddress.Loopback)));

            control.Write("http://127.0.0.1:8472/");
            var token = TrakHoundInstanceControl.Read(_profilePath).Token;
            control.Delete();

            Assert.Null(TrakHoundInstanceControl.Read(_profilePath));
            Assert.False(control.IsAuthorized(CreateContext(token, IPAddress.Loopback)));
        }


        private static IEnumerable<MethodInfo> GetControlActions()
        {
            return typeof(TrakHoundAuthenticationMiddleware).Assembly.GetTypes()
                .Where(o => typeof(ControllerBase).IsAssignableFrom(o) && !o.IsAbstract)
                .SelectMany(o => o.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(o => o.GetCustomAttribute<TrakHoundInstanceControlAttribute>() != null);
        }

        [Fact]
        public void ControlActions_AreTheExpectedOnes()
        {
            var routes = GetControlActions().Select(o => o.GetCustomAttribute<HttpPostAttribute>()?.Template).OrderBy(o => o).ToArray();
            Assert.Equal(new[] { "_instances/restart", "_instances/start", "_instances/stop", "maintenance" }, routes);
        }

        [Fact]
        public void ControlActions_ArePostWritesOfAProtectedResource()
        {
            Assert.All(GetControlActions(), action =>
            {
                Assert.NotNull(action.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(action.GetCustomAttribute<TrakHoundSystemWriteAttribute>());
                Assert.NotNull(action.DeclaringType.GetCustomAttribute<TrakHoundSystemResourceAttribute>());
            });
        }
    }
}
