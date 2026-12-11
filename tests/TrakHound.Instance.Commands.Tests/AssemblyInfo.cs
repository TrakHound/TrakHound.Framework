// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

// The commands set process wide paths (ex. TrakHoundDataDirectory.Path, which the "_temp" directory is in), as the trakhound process runs
// one command. Tests running commands in parallel would move each other's temp directory (and delete it) in the middle of a command
[assembly: CollectionBehavior(DisableTestParallelization = true)]
