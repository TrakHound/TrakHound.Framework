// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Instance.Security
{
    /// <summary>
    /// The Control Token that lets the trakhound commands on the same machine start, stop and restart the running Instance (and run its Log
    /// Maintenance) without an API Key. The Instance writes a new Token and the URL it's reached at to "[profile]/.local/control.json" each
    /// time it starts, readable only by the account it runs as. Whoever can read that file can already change the Instance's security files,
    /// so the Token gives them nothing more. It's only accepted from the same machine, and only by the Actions marked with
    /// <see cref="TrakHoundInstanceControlAttribute"/>
    /// </summary>
    public sealed class TrakHoundInstanceControl
    {
        public const string Filename = "control.json";
        public const string Header = "X-TrakHound-Control-Token";
        private const string _prefix = "thc_";
        private const int _secretBytes = 32;

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { WriteIndented = true };

        private byte[] _hash;


        /// <summary>
        /// The file the Token is written to
        /// </summary>
        public string Path { get; }


        public TrakHoundInstanceControl(string profilePath)
        {
            Path = GetPath(profilePath);
        }

        public static string GetPath(string profilePath) => System.IO.Path.Combine(TrakHoundInstanceLocalFiles.GetDirectory(profilePath), Filename);


        /// <summary>
        /// Creates a new Token (the previous one stops working) and writes it with the URL. Returns false if the file couldn't be written
        /// </summary>
        public bool Write(string url)
        {
            var token = _prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(_secretBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            _hash = GetHash(token);

            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));

                // A new file that only the owner can read, moved over the previous one so it's never read partly written
                var temporaryPath = Path + ".tmp";
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                using (var stream = new FileStream(temporaryPath, TrakHoundFilePermissions.CreateNewOptions()))
                {
                    JsonSerializer.Serialize(stream, new TrakHoundInstanceControlFile { Url = url, Token = token }, _jsonOptions);
                }
                File.Move(temporaryPath, Path, true);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// Deletes the file (when the Instance stops), so a command doesn't call an Instance that isn't running
        /// </summary>
        public void Delete()
        {
            _hash = null;
            try { if (File.Exists(Path)) File.Delete(Path); } catch { }
        }

        /// <summary>
        /// Whether the Request was made from the same machine with the current Token
        /// </summary>
        public bool IsAuthorized(HttpContext context)
        {
            var token = context?.Request.Headers[Header].FirstOrDefault();
            if (string.IsNullOrEmpty(token) || _hash == null) return false;
            if (!TrakHound.Security.TrakHoundModuleTokenManager.IsLocalRequest(context)) return false;

            return CryptographicOperations.FixedTimeEquals(GetHash(token.Trim()), _hash);
        }

        public static bool HasToken(HttpContext context) => !string.IsNullOrEmpty(context?.Request.Headers[Header].FirstOrDefault());

        /// <summary>
        /// Reads the file a running Instance wrote (null if there is none, or it can't be read)
        /// </summary>
        public static TrakHoundInstanceControlFile Read(string profilePath)
        {
            try
            {
                var path = GetPath(profilePath);
                if (!File.Exists(path)) return null;

                var file = JsonSerializer.Deserialize<TrakHoundInstanceControlFile>(File.ReadAllText(path), _jsonOptions);
                return !string.IsNullOrEmpty(file?.Url) && !string.IsNullOrEmpty(file.Token) ? file : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return null;
            }
        }

        private static byte[] GetHash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    public sealed class TrakHoundInstanceControlFile
    {
        /// <summary>
        /// The URL a process on the same machine reaches the System API at
        /// </summary>
        [JsonPropertyName("url")]
        public string Url { get; set; }

        [JsonPropertyName("token")]
        public string Token { get; set; }
    }

    /// <summary>
    /// The System API Action can also be called with the Instance's Control Token (see <see cref="TrakHoundInstanceControl"/>)
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class TrakHoundInstanceControlAttribute : Attribute
    {
    }
}
