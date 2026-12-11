// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using NLog;

namespace TrakHound.Instance.Configurations
{
    /// <summary>
    /// Applies changes made to the Instance's files outside of the Admin Interface (ex. by the trakhound commands, a script or by hand) while it
    /// runs : the Settings, the Package Sources, the security files and the Licenses. Each check compares its files with what was read (by their write times
    /// and sizes, see TrakHoundFileSignature) and reads them again if they changed. Polled rather than watched, so it works the same on network
    /// and container volumes
    /// </summary>
    internal sealed class TrakHoundFileMonitor : BackgroundService
    {
        public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

        private readonly List<(string Name, Action Check)> _checks = new List<(string, Action)>();
        private readonly TimeSpan _interval;
        private readonly Logger _logger;


        public TrakHoundFileMonitor(Logger logger, TimeSpan? interval = null)
        {
            _logger = logger;
            _interval = interval ?? DefaultInterval;
        }

        /// <summary>
        /// Adds a check (called every interval, never at the same time as another)
        /// </summary>
        public void Add(string name, Action check)
        {
            lock (_checks) _checks.Add((name, check));
        }

        public void CheckAll()
        {
            List<(string Name, Action Check)> checks;
            lock (_checks) checks = _checks.ToList();

            foreach (var check in checks)
            {
                try
                {
                    check.Check();
                }
                catch (Exception ex)
                {
                    _logger?.Warn($"{check.Name} couldn't be read again after a change : {ex.Message}");
                }
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(_interval);
            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken)) CheckAll();
            }
            catch (OperationCanceledException) { }
        }
    }
}
