// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Clients;
using TrakHound.Logging;
using TrakHound.Packages;
using TrakHound.Security;
using TrakHound.Volumes;

namespace TrakHound.Blazor.Routing
{
    /// <summary>
    /// The included App's context for a Page mounted in a host App (the Route's own App context is the host's)
    /// </summary>
    public class TrakHoundRouteExtension
    {
        /// <summary>
        /// The ID of the included App's Configuration
        /// </summary>
        public string AppId { get; set; }

        public string AppName { get; set; }

        public TrakHoundPackage Package { get; set; }

        public ITrakHoundClient Client { get; set; }

        public ITrakHoundVolume Volume { get; set; }

        public ITrakHoundLogger Logger { get; set; }

        /// <summary>
        /// The included App Configuration's Parameters
        /// </summary>
        public Dictionary<string, object> Parameters { get; set; }

        /// <summary>
        /// The host's route plus the entry's prefix, so GetPath() links in the included App stay within the host
        /// </summary>
        public string BasePath { get; set; }

        public string BaseLocation { get; set; }

        /// <summary>
        /// The entry's prefix under the host's route
        /// </summary>
        public string ExtensionRoute { get; set; }

        /// <summary>
        /// The Page's ID from the included App's extensionPages
        /// </summary>
        public string PageId { get; set; }

        /// <summary>
        /// The included App's Session for the Page (set by the Router)
        /// </summary>
        public ITrakHoundSession Session { get; set; }

        /// <summary>
        /// Set by the Router when the signed in user may not open the Page (rendered in the host's layout)
        /// </summary>
        public bool NotAuthorized { get; set; }


        public TrakHoundRouteExtension Copy()
        {
            return (TrakHoundRouteExtension)MemberwiseClone();
        }
    }
}
