// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrakHound.Instance.Security;
using TrakHound.Instances;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Calls the running Instance's Control routes (start, stop, restart, log maintenance) with the Control Token it wrote to its Profile
    /// (see TrakHoundInstanceControl), so a command on the same machine can act on it without an API Key
    /// </summary>
    internal sealed class InstanceControlClient : IDisposable
    {
        /// <summary>
        /// How many seconds to wait for an Instance that is starting (or stopping) before failing. Default 60
        /// </summary>
        public const string WaitVariable = "TRAKHOUND_CONTROL_WAIT";

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        private static readonly TimeSpan _retryInterval = TimeSpan.FromSeconds(1);

        private readonly HttpClient _httpClient;
        private readonly string _profilePath;
        private readonly TimeSpan _wait;
        private TrakHoundInstanceControlFile _file;


        private InstanceControlClient(string profilePath, TrakHoundInstanceControlFile file, TimeSpan wait)
        {
            _profilePath = profilePath;
            _file = file;
            _wait = wait;
            _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) }; // A restart waits for every module to stop and start
        }

        public void Dispose() => _httpClient.Dispose();


        /// <summary>
        /// Whether the Instance of the Profile is running (its run marker is current)
        /// </summary>
        public static bool IsRunning(string profilePath) => TrakHoundInstanceLifetimeMonitor.IsRunning(profilePath);

        /// <summary>
        /// The Client for the running Instance of the Profile. Null (with the reason) if it isn't running, or its Control file can't be read.
        /// An Instance that is still starting writes its Control file when its HTTP server has started, so that is waited for
        /// </summary>
        public static InstanceControlClient Open(TrakHoundCommandContext context, string profilePath, out string error)
        {
            error = null;
            if (!IsRunning(profilePath))
            {
                error = "The Instance isn't running (start its service, or run 'trakhound run')";
                return null;
            }

            var wait = GetWait(context);
            var deadline = DateTime.UtcNow + wait;
            var file = TrakHoundInstanceControl.Read(profilePath);
            while (file == null && !File.Exists(TrakHoundInstanceControl.GetPath(profilePath)) && DateTime.UtcNow < deadline && IsRunning(profilePath))
            {
                Thread.Sleep(_retryInterval);
                file = TrakHoundInstanceControl.Read(profilePath);
            }

            if (file == null)
            {
                error = $"The Instance's Control file can't be read ({TrakHoundInstanceControl.GetPath(profilePath)}). Run the command as the account the Instance runs as (ex. with sudo, or from an administrator prompt)";
                return null;
            }

            return new InstanceControlClient(profilePath, file, wait);
        }

        private static TimeSpan GetWait(TrakHoundCommandContext context)
        {
            var value = context?.GetEnvironmentVariable?.Invoke(WaitVariable);
            return int.TryParse(value, out var seconds) && seconds >= 0 ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromSeconds(60);
        }


        /// <summary>
        /// Posts to a Control route (ex. "_instances/restart"). Returns the Instance after the action, or null with the error
        /// </summary>
        public Task<(TrakHoundInstanceInformation Information, string Error)> Post(string route) => Post<TrakHoundInstanceInformation>(route);

        /// <summary>
        /// Posts to a Control route and reads its response as T. Returns null with the error when the route doesn't return 200.
        /// While the Instance is starting or stopping (its Control file is from before it restarted, it can't be reached yet, or it answers
        /// that it's Starting or Stopping), the request is sent again until the wait ends
        /// </summary>
        public async Task<(T Result, string Error)> Post<T>(string route) where T : class, new()
        {
            var deadline = DateTime.UtcNow + _wait;
            while (true)
            {
                var (result, error, retry) = await Send<T>(route);
                if (result != null || !retry || DateTime.UtcNow >= deadline) return (result, error);

                await Task.Delay(_retryInterval);
                _file = TrakHoundInstanceControl.Read(_profilePath) ?? _file; // A new token when the Instance has restarted
            }
        }

        private async Task<(T Result, string Error, bool Retry)> Send<T>(string route) where T : class, new()
        {
            var url = $"{_file.Url.TrimEnd('/')}/{route}";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("") };
                request.Headers.Add(TrakHoundInstanceControl.Header, _file.Token);
                using var response = await _httpClient.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        return (JsonSerializer.Deserialize<T>(body, _jsonOptions) ?? new T(), null, false);
                    }
                    catch (JsonException)
                    {
                        return (new T(), null, false);
                    }
                }

                switch (response.StatusCode)
                {
                    case HttpStatusCode.Unauthorized:
                        return (null, "The Instance refused the Control Token (its Control file may be from before it restarted). Try again", true);

                    case HttpStatusCode.Conflict:
                        var message = !string.IsNullOrWhiteSpace(body) ? body.Trim().Trim('"') : "The Instance can't do that in its current state";
                        var changing = message.Contains(nameof(TrakHoundInstanceStatus.Starting)) || message.Contains(nameof(TrakHoundInstanceStatus.Stopping));
                        return (null, message, changing);

                    default:
                        return (null, $"The Instance returned {(int)response.StatusCode} ({response.ReasonPhrase}){(!string.IsNullOrWhiteSpace(body) ? $" : {body.Trim()}" : null)}", false);
                }
            }
            catch (HttpRequestException ex)
            {
                return (null, $"The Instance can't be reached at ({_file.Url}) : {ex.Message}", true);
            }
            catch (TaskCanceledException)
            {
                return (null, $"The Instance didn't answer within {_httpClient.Timeout.TotalMinutes:N0} minutes", false);
            }
        }
    }
}
