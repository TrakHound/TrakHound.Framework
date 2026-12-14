// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

global using System;
global using System.Collections.Generic;
global using System.Linq;

namespace System.Runtime.CompilerServices
{
    // init accessors (used by the shared rule files) need this type, which netstandard2.0 doesn't have
    internal static class IsExternalInit { }
}
