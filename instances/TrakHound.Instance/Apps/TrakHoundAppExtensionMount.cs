// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Apps;

namespace TrakHound.Instance.Apps
{
    /// <summary>
    /// An entry of a host App's extensions file as the Route Manager mounted it
    /// </summary>
    public class TrakHoundAppExtensionMount
    {
        public string HostAppId { get; set; }

        /// <summary>
        /// The entry, with its Status set
        /// </summary>
        public TrakHoundAppExtension Extension { get; set; }

        /// <summary>
        /// The mounted Pages, in the order of the included App's extensionPages
        /// </summary>
        public List<TrakHoundAppExtensionMountedPage> Pages { get; set; } = new List<TrakHoundAppExtensionMountedPage>();
    }

    public class TrakHoundAppExtensionMountedPage
    {
        public TrakHoundAppExtensionPage Page { get; set; }

        /// <summary>
        /// The Page's Component Type (in the included App's Package)
        /// </summary>
        public Type PageType { get; set; }

        /// <summary>
        /// The Page's path relative to the host's route (prefix + the Page's own route)
        /// </summary>
        public string Path { get; set; }

        /// <summary>
        /// The per-mount Security Resource in the host (app:{hostAppId}:{page class full name})
        /// </summary>
        public string HostResourceId { get; set; }

        /// <summary>
        /// The included App's own Security Resource for the Page
        /// </summary>
        public string ResourceId { get; set; }
    }
}
