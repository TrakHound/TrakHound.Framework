// Copyright (c) 2024 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace TrakHound.Deployments
{
    public partial class TrakHoundDeployment
    {
        /// <summary>
        /// The file extension of a Deployment file (a zip archive)
        /// </summary>
        public const string FileExtension = ".thd";

        /// <summary>
        /// The name of the directory that Deployments are stored in
        /// </summary>
        public const string DeploymentDirectory = "deployments";

        /// <summary>
        /// The name of the Information entry (the serialized TrakHoundDeployment) in a Deployment archive
        /// </summary>
        public const string InformationFile = "information.json";

        /// <summary>
        /// The name of the Manifest entry in a Deployment archive
        /// </summary>
        public const string ManifestFile = "manifest.json";

        /// <summary>
        /// The file extension of a Deployment Information file
        /// </summary>
        public const string InformationFileExtension = ".thdi";

        /// <summary>
        /// The name of the file written to the Information Path when a Deployment is Installed (records the installed Deployment)
        /// </summary>
        public const string DeploymentFile = "trakhound-deployment.json";


        /// <summary>
        /// The filename (without extension) of a Deployment's ReadMe
        /// </summary>
        public const string ReadMeFilename = "Readme";

        /// <summary>
        /// The file extensions a Deployment's ReadMe can have
        /// </summary>
        public static readonly IEnumerable<string> ReadMeFileExtensions = new string[] { ".md", ".txt" };


        /// <summary>
        /// A unique Identifier for the Deployment (an MD5 Hash of the ProfileId and Version)
        /// </summary>
        [JsonPropertyName("id")]
        public string Id => GenerateId(this);

        /// <summary>
        /// The ID of the Deployment Profile that the Deployment was created for
        /// </summary>
        [JsonPropertyName("profileId")]
        public string ProfileId { get; set; }

        /// <summary>
        /// The Version of the Deployment
        /// </summary>
        [JsonPropertyName("version")]
        public string Version { get; set; }

        /// <summary>
        /// A description of the Deployment
        /// </summary>
        [JsonPropertyName("description")]
        public string Description { get; set; }

        /// <summary>
        /// When the Deployment was created
        /// </summary>
        [JsonPropertyName("buildDate")]
        public DateTime BuildDate { get; set; }

        /// <summary>
        /// The Device ID the Deployment was created for (null for any Device). It can only be installed on that Device, and only then does it carry Licenses
        /// </summary>
        [JsonPropertyName("targetDeviceId")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string TargetDeviceId { get; set; }

        /// <summary>
        /// An MD5 Hash of the ProfileId, Id, Version, and BuildDate (used to tell if a different Deployment is installed)
        /// </summary>
        [JsonPropertyName("hash")]
        public string Hash => GenerateHash(this);

        private readonly Dictionary<string, object> _metadata = new Dictionary<string, object>();
        /// <summary>
        /// Additional properties of the Deployment (ex. whether it is Incremental). Setting merges the entries into the existing Metadata
        /// </summary>
        [JsonPropertyName("metadata")]
        public Dictionary<string, object> Metadata
        {
            get => _metadata;
            set
            {
                if (!value.IsNullOrEmpty())
                {
                    foreach (var entry in value)
                    {
                        _metadata.Remove(entry.Key);
                        _metadata.Add(entry.Key, entry.Value);
                    }
                }
            }
        }


        /// <summary>
        /// Generates the ID of the Deployment from its ProfileId and Version (null if the Deployment is null)
        /// </summary>
        public static string GenerateId(TrakHoundDeployment package)
        {
            if (package != null)
            {
                return GenerateId(package.ProfileId, package.Version);
            }

            return null;
        }

        /// <summary>
        /// Generates a Deployment ID as an MD5 Hash of the ProfileId and Version (only the ProfileId if the Version is null or empty)
        /// </summary>
        public static string GenerateId(string profileId, string version)
        {
            if (!string.IsNullOrEmpty(profileId) && !string.IsNullOrEmpty(version))
            {
                return $"{profileId}:{version}".ToMD5Hash();
            }
            else
            {
                return $"{profileId}".ToMD5Hash();
            }
        }

        /// <summary>
        /// Generates the Hash of the Deployment (null if the Deployment is null)
        /// </summary>
        public static string GenerateHash(TrakHoundDeployment package)
        {
            if (package != null)
            {
                return $"{package.ProfileId}:{package.Id}:{package.Version}:{package.BuildDate.ToUnixTime()}".ToMD5Hash();
            }

            return null;
        }


        #region "Information"

        /// <summary>
        /// Reads the installed Deployment Information file from the directory (defaults to the application directory; relative paths are relative to it). Returns null if not found
        /// </summary>
        public static TrakHoundDeployment ReadInformation(string directory = null)
        {
            var path = directory;
            if (string.IsNullOrEmpty(path)) path = AppDomain.CurrentDomain.BaseDirectory;
            else if (!Path.IsPathRooted(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
            path = Path.Combine(path, DeploymentFile);

            return ReadInformationFromFile(path);
        }

        /// <summary>
        /// Reads Deployment Information from a JSON file (null if the file doesn't exist or can't be read)
        /// </summary>
        public static TrakHoundDeployment ReadInformationFromFile(string packageInformationPath)
        {
            if (!string.IsNullOrEmpty(packageInformationPath))
            {
                try
                {
                    if (File.Exists(packageInformationPath))
                    {
                        // Read JSON Information File
                        var json = File.ReadAllText(packageInformationPath);

                        // Deserialize to TrakHoundDeployment
                        return JsonSerializer.Deserialize<TrakHoundDeployment>(json);
                    }
                }
                catch { }
            }

            return null;
        }

        /// <summary>
        /// Reads the Information entry from a Deployment file (null if the file doesn't exist or isn't a valid Deployment)
        /// </summary>
        public static TrakHoundDeployment ReadInformationFromDeployment(string packagePath)
        {
            if (!string.IsNullOrEmpty(packagePath))
            {
                try
                {
                    if (File.Exists(packagePath))
                    {
                        using (var fileStream = new FileStream(packagePath, FileMode.Open))
                        {
                            return ReadInformationFromStream(fileStream);
                        }
                    }
                }
                catch { }
            }

            return null;
        }


        /// <summary>
        /// Reads the Information entry from the contents of a Deployment file (null if it isn't a valid Deployment)
        /// </summary>
        public static TrakHoundDeployment ReadInformationFromDeployment(byte[] packageBytes)
        {
            if (packageBytes != null)
            {
                try
                {
                    using (var inputStream = new MemoryStream(packageBytes))
                    {
                        return ReadInformationFromStream(inputStream);
                    }
                }
                catch { }
            }

            return null;
        }

        private static TrakHoundDeployment ReadInformationFromStream(Stream stream)
        {
            if (stream != null)
            {
                try
                {
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        if (archive.Entries != null && archive.Entries.Count > 0)
                        {
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.Name == InformationFile)
                                {
                                    using (var outputStream = new MemoryStream())
                                    {
                                        var entryStream = entry.Open();
                                        entryStream.CopyTo(outputStream);
                                        var bytes = outputStream.ToArray();
                                        var json = Encoding.UTF8.GetString(bytes);
                                        return JsonSerializer.Deserialize<TrakHoundDeployment>(json);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            return null;
        }


        /// <summary>
        /// Reads the Manifest entry from the contents of a Deployment file (null if it isn't a valid Deployment)
        /// </summary>
        public static TrakHoundDeploymentManifest ReadManifestFromDeployment(byte[] packageBytes)
        {
            if (packageBytes != null)
            {
                try
                {
                    using (var inputStream = new MemoryStream(packageBytes))
                    {
                        return ReadManifestFromStream(inputStream);
                    }
                }
                catch { }
            }

            return null;
        }

        private static TrakHoundDeploymentManifest ReadManifestFromStream(Stream stream)
        {
            if (stream != null)
            {
                try
                {
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        if (archive.Entries != null && archive.Entries.Count > 0)
                        {
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.Name == ManifestFile)
                                {
                                    using (var outputStream = new MemoryStream())
                                    {
                                        var entryStream = entry.Open();
                                        entryStream.CopyTo(outputStream);
                                        var bytes = outputStream.ToArray();
                                        var json = Encoding.UTF8.GetString(bytes);
                                        return JsonSerializer.Deserialize<TrakHoundDeploymentManifest>(json);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            return null;
        }

        #endregion

    }
}
