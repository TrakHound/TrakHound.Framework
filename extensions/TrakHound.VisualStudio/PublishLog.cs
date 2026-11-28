// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.VisualStudio.Extensibility.UI;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Text;

namespace TrakHound.VisualStudio
{
    /// <summary>
    /// The output of the current (or last) Publish. Shared (as a singleton) by the PublishPackageCommand and the PublishToolWindow,
    /// and used as the Data Context of the PublishToolWindowControl
    /// </summary>
    [DataContract]
    internal class PublishLog : NotifyPropertyChangedObject
    {
        // Each Output update sends the whole text to Visual Studio, so lines are batched
        private static readonly TimeSpan _updateInterval = TimeSpan.FromMilliseconds(200);

        private const string IdleStatus = "No TrakHound Package has been Published";

        private readonly object _lock = new();
        private readonly StringBuilder _output = new();
        private readonly Stopwatch _lastUpdate = new();
        private string _outputText = string.Empty;
        private string _status = IdleStatus;
        private string _statusIcon;
        private bool _isRunning;


        [DataMember]
        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        /// <summary>
        /// The Visual Studio image for the state (a "KnownMonikers." name, which the Remote UI Image reads), or null before the first Publish
        /// </summary>
        [DataMember]
        public string StatusIcon
        {
            get => _statusIcon;
            private set
            {
                if (SetProperty(ref _statusIcon, value)) RaiseNotifyPropertyChangedEvent(nameof(HasStatusIcon));
            }
        }

        [DataMember]
        public bool HasStatusIcon => !string.IsNullOrEmpty(_statusIcon);

        [DataMember]
        public bool IsRunning
        {
            get => _isRunning;
            private set => SetProperty(ref _isRunning, value);
        }

        [DataMember]
        public string Output
        {
            get => _outputText;
            private set => SetProperty(ref _outputText, value);
        }


        public void Start(string status)
        {
            lock (_lock)
            {
                _output.Clear();
                _lastUpdate.Restart();
                Output = string.Empty;
                Status = status;
                StatusIcon = "KnownMonikers.StatusRunning";
                IsRunning = true;
            }
        }

        public void AppendLine(string line)
        {
            lock (_lock)
            {
                _output.AppendLine(line);

                if (_lastUpdate.Elapsed >= _updateInterval)
                {
                    Output = _output.ToString();
                    _lastUpdate.Restart();
                }
            }
        }

        /// <summary>
        /// Back to how it was before the first Publish (the Output pane keeps its text)
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _output.Clear();
                Output = string.Empty;
                Status = IdleStatus;
                StatusIcon = null;
                IsRunning = false;
            }
        }

        public void Complete(string status, PublishResult result)
        {
            lock (_lock)
            {
                Output = _output.ToString();
                Status = status;
                StatusIcon = result switch
                {
                    PublishResult.Succeeded => "KnownMonikers.StatusOK",
                    PublishResult.Cancelled => "KnownMonikers.StatusStopped",
                    _ => "KnownMonikers.StatusError",
                };
                IsRunning = false;
            }
        }
    }

    internal enum PublishResult
    {
        Succeeded,
        Failed,
        Cancelled
    }
}
