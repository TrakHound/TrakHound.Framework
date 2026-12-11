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
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

        private readonly HttpClient _httpClient;
        private readonly string _url;


        private InstanceControlClient(TrakHoundInstanceControlFile file, TimeSpan timeout)
        {
            _url = file.Url.TrimEnd('/');
            _httpClient = new HttpClient { Timeout = timeout };
            _httpClient.DefaultRequestHeaders.Add(TrakHoundInstanceControl.Header, file.Token);
        }

        public void Dispose() => _httpClient.Dispose();


        /// <summary>
        /// Whether the Instance of the Profile is running (its run marker is current)
        /// </summary>
        public static bool IsRunning(string profilePath) => TrakHoundInstanceLifetimeMonitor.IsRunning(profilePath);

        /// <summary>
        /// The Client for the running Instance of the Profile. Null (with the reason) if it isn't running or its Control file can't be read
        /// </summary>
        public static InstanceControlClient Open(string profilePath, out string error, TimeSpan? timeout = null)
        {
            error = null;
            if (!IsRunning(profilePath))
            {
                error = "The Instance isn't running (start its service, or run 'trakhound run')";
                return null;
            }

            var file = TrakHoundInstanceControl.Read(profilePath);
            if (file == null)
            {
                error = $"The Instance's Control file can't be read ({TrakHoundInstanceControl.GetPath(profilePath)}). Run the command as the account the Instance runs as (ex. with sudo, or from an administrator prompt)";
                return null;
            }

            return new InstanceControlClient(file, timeout ?? TimeSpan.FromMinutes(5));
        }


        /// <summary>
        /// Posts to a Control route (ex. "_instances/restart"). Returns the Instance after the action, or null with the error
        /// </summary>
        public Task<(TrakHoundInstanceInformation Information, string Error)> Post(string route) => Post<TrakHoundInstanceInformation>(route);

        /// <summary>
        /// Posts to a Control route and reads its response as T. Returns null with the error when the route doesn't return 200
        /// </summary>
        public async Task<(T Result, string Error)> Post<T>(string route) where T : class, new()
        {
            try
            {
                using var response = await _httpClient.PostAsync($"{_url}/{route}", new StringContent(""));
                var body = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        return (JsonSerializer.Deserialize<T>(body, _jsonOptions) ?? new T(), null);
                    }
                    catch (JsonException)
                    {
                        return (new T(), null);
                    }
                }

                return (null, response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => "The Instance refused the Control Token (it may have restarted since it was read). Try again",
                    HttpStatusCode.Conflict => !string.IsNullOrWhiteSpace(body) ? body.Trim() : "The Instance can't do that in its current state",
                    _ => $"The Instance returned {(int)response.StatusCode} ({response.ReasonPhrase}){(!string.IsNullOrWhiteSpace(body) ? $" : {body.Trim()}" : null)}"
                });
            }
            catch (HttpRequestException ex)
            {
                return (null, $"The Instance can't be reached at ({_url}) : {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                return (null, $"The Instance didn't answer within {_httpClient.Timeout.TotalMinutes:N0} minutes");
            }
        }
    }
}
