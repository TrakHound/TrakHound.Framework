// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Security;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Instance.Security
{
    /// <summary>
    /// The Security Profile files of a Configuration Profile (each "security/*.config.yaml" file holds one Profile). Read the same way by
    /// the Instance and the 'trakhound security profiles' commands, so both find a Profile by its ID whatever its file is named
    /// </summary>
    public static class TrakHoundSecurityProfileFiles
    {
        public const string DirectoryName = "security";
        public const string FileExtension = ".config.yaml";
        public const string SearchPattern = "*" + FileExtension;


        public static string GetDirectory(string configurationProfilePath) => Path.Combine(configurationProfilePath, DirectoryName);

        /// <summary>
        /// The file a new Profile is saved in
        /// </summary>
        public static string GetPath(string directory, string profileId)
        {
            var error = ValidateId(profileId);
            if (error != null) throw new ArgumentException(error);

            return Path.Combine(directory, $"{profileId}{FileExtension}");
        }

        /// <summary>
        /// Returns the reason the ID can't be used for a new Profile (null if it can). It names the Profile's file, so only letters, numbers, '-', '_' and '.' are allowed
        /// </summary>
        public static string ValidateId(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return "An ID is required.";
            if (profileId.Length > 100) return "The ID must be 100 characters or less.";
            if (profileId.StartsWith('.') || !profileId.All(o => char.IsLetterOrDigit(o) || o == '-' || o == '_' || o == '.')) return "The ID can only contain letters, numbers, '-', '_', and '.' (and can't start with '.').";
            return null;
        }

        /// <summary>
        /// Reads every Profile file. A file that can't be used is returned with the reason (and no Profile), and a Profile ID
        /// that is in more than one file is only read from the first (by file name)
        /// </summary>
        public static List<TrakHoundSecurityProfileFile> ReadAll(string directory)
        {
            var files = new List<TrakHoundSecurityProfileFile>();
            if (!Directory.Exists(directory)) return files;

            var ids = new HashSet<string>();
            foreach (var path in Directory.GetFiles(directory, SearchPattern).OrderBy(o => o, StringComparer.Ordinal))
            {
                var profile = Read(path, out var error);
                if (profile != null && !ids.Add(profile.Id))
                {
                    profile = null;
                    error = "Its ID is used by another file";
                }

                files.Add(new TrakHoundSecurityProfileFile(path, profile, error));
            }

            return files;
        }

        /// <summary>
        /// Reads a Profile file. Returns null, with the reason, if it can't be used
        /// </summary>
        public static TrakHoundSecurityProfile Read(string path, out string error)
        {
            try
            {
                var text = File.ReadAllText(path);
                var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build();
                var profile = string.IsNullOrWhiteSpace(text) ? null : deserializer.Deserialize<TrakHoundSecurityProfile>(text);

                // A file written by hand keeps its ID, whatever it is : the ID only names the file of a new Profile
                error = profile == null ? "The file is empty" : string.IsNullOrWhiteSpace(profile.Id) ? "It has no ID" : null;
                return error == null ? profile : null;
            }
            catch (Exception ex)
            {
                error = $"The file can't be read : {ex.Message}";
                return null;
            }
        }

        /// <summary>
        /// Writes the Profile to a temporary file first, so a failed write never leaves a partial file. Returns the reason it wasn't written (null when it was)
        /// </summary>
        public static string Write(string path, TrakHoundSecurityProfile profile)
        {
            var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
            return WriteText(path, serializer.Serialize(profile));
        }

        public static string WriteText(string path, string text)
        {
            var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tempPath, text);
                File.Move(tempPath, path, true);
                return null;
            }
            catch (Exception ex)
            {
                try { File.Delete(tempPath); } catch { }
                return $"The Security Profile could not be saved : {ex.Message}";
            }
        }
    }

    /// <summary>
    /// A Security Profile file : the Profile it holds, or why it can't be used
    /// </summary>
    public record TrakHoundSecurityProfileFile(string Path, TrakHoundSecurityProfile Profile, string Error);
}
