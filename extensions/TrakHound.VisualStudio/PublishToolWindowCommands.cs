// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;
using Microsoft.VisualStudio.Extensibility.Shell;

namespace TrakHound.VisualStudio
{
    // The commands on the PublishToolWindow toolbar. Extension commands can't be enabled and disabled while Visual Studio runs
    // (only by an Activation Constraint), so each one does nothing (or says why) when there is nothing for it to do

    /// <summary>
    /// Stops the running Publish
    /// </summary>
    [VisualStudioContribution]
    internal class CancelPublishCommand : Command
    {
        public override CommandConfiguration CommandConfiguration => new("%TrakHound.VisualStudio.CancelPublishCommand.DisplayName%")
        {
            Icon = new(ImageMoniker.KnownValues.Stop, IconSettings.IconOnly),
            TooltipText = "%TrakHound.VisualStudio.CancelPublishCommand.TooltipText%",
        };

        public override Task ExecuteCommandAsync(IClientContext context, CancellationToken cancellationToken)
        {
            PublishCommand.CancelPublish();
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Runs the last Publish again with the same Projects and Target (without showing the dialogs)
    /// </summary>
    [VisualStudioContribution]
    internal class PublishAgainCommand : PublishCommand
    {
        public PublishAgainCommand(PublishLog log) : base(log) { }


        public override CommandConfiguration CommandConfiguration => new("%TrakHound.VisualStudio.PublishAgainCommand.DisplayName%")
        {
            Icon = new(ImageMoniker.KnownValues.Restart, IconSettings.IconOnly),
            TooltipText = "%TrakHound.VisualStudio.PublishAgainCommand.TooltipText%",
        };

        public override async Task ExecuteCommandAsync(IClientContext context, CancellationToken cancellationToken)
        {
            var publish = LastPublish;
            if (publish == null)
            {
                await ShowMessageAsync("Nothing has been Published yet. Use Publish TrakHound Package or Publish TrakHound Packages... first", PromptOptions.OK, cancellationToken);
                return;
            }

            if (!await TryStartAsync(cancellationToken)) return;

            try
            {
                await RunPublishAsync(publish, cancellationToken);
            }
            finally
            {
                Stop();
            }
        }
    }

    /// <summary>
    /// Clears the output of the last Publish (not while one is running)
    /// </summary>
    [VisualStudioContribution]
    internal class ClearPublishOutputCommand : Command
    {
        private readonly PublishLog _log;


        public ClearPublishOutputCommand(PublishLog log)
        {
            _log = log;
        }


        public override CommandConfiguration CommandConfiguration => new("%TrakHound.VisualStudio.ClearPublishOutputCommand.DisplayName%")
        {
            Icon = new(ImageMoniker.KnownValues.ClearWindowContent, IconSettings.IconOnly),
            TooltipText = "%TrakHound.VisualStudio.ClearPublishOutputCommand.TooltipText%",
        };

        public override Task ExecuteCommandAsync(IClientContext context, CancellationToken cancellationToken)
        {
            if (!PublishCommand.IsPublishing) _log.Clear();
            return Task.CompletedTask;
        }
    }
}
