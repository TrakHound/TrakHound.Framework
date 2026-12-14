// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// How much a Finding matters to the Grade
    /// </summary>
    public enum TrakHoundConformanceSeverity
    {
        /// <summary>
        /// Shown, but never changes the Grade
        /// </summary>
        Info,

        /// <summary>
        /// Something the framework allows with a reason (most can be covered by a declared Capability)
        /// </summary>
        Warning,

        /// <summary>
        /// Something the framework's design doesn't allow
        /// </summary>
        Error
    }
}
