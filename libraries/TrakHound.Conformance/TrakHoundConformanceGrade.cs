// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// How well a Package follows the framework's design. A Grade below Conforms is always shown with the Findings that set it
    /// </summary>
    public enum TrakHoundConformanceGrade
    {
        /// <summary>
        /// No Errors or Warnings, and no declared Capabilities
        /// </summary>
        Conforms,

        /// <summary>
        /// No Errors or Warnings once declared Capabilities are applied
        /// </summary>
        ConformsWithDeclaredCapabilities,

        /// <summary>
        /// No Errors, but Warnings that aren't declared or explained. Used until Capability declarations are required
        /// </summary>
        ConformsWithWarnings,

        /// <summary>
        /// Errors or Warnings, each one an Exception with the author's reason
        /// </summary>
        DoesNotConformIntentional,

        /// <summary>
        /// Errors with no reason given
        /// </summary>
        DoesNotConform
    }
}
