// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Apps;

namespace TrakHound.Blazor.Services
{
    public class TrakHoundAppService : ITrakHoundScopedAppInjectionService, IDisposable
    {
        private readonly ITrakHoundAppProvider _appProvider;
        private int _refreshVersion;
        private int _claimedRefreshVersion;


        public event EventHandler RefreshRequested;


        private readonly HashSet<string> _appIds = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// The App of the components on the page. A page of another App mounted in a host has two (the host's layout and the included App's page), and a Refresh of either reaches it
        /// </summary>
        public string AppId
        {
            get => _appId;
            set
            {
                _appId = value;
                if (value != null) lock (_appIds) _appIds.Add(value);
            }
        }
        private string _appId;

        public string ConnectionId { get; set; }

       
        public TrakHoundAppService() { }

        public TrakHoundAppService(ITrakHoundAppProvider appProvider)
        {
            _appProvider = appProvider;
            _appProvider.AppRefreshRequested += AppRefreshRequested;
            _appProvider.ConnectionRefreshRequested += ConnectionRefreshRequested;
        }

        public void Dispose()
        {
            if (_appProvider != null)
            {
                _appProvider.AppRefreshRequested -= AppRefreshRequested;
                _appProvider.ConnectionRefreshRequested -= ConnectionRefreshRequested;
            }
        }

        private void AppRefreshRequested(string appId, int delay)
        {
            bool found;
            lock (_appIds) found = appId != null && _appIds.Contains(appId);
            if (found) OnRefreshRequested();
        }

        private void ConnectionRefreshRequested(string connectionId, int delay)
        {
            if (ConnectionId == connectionId) OnRefreshRequested();
        }

        private void OnRefreshRequested()
        {
            Interlocked.Increment(ref _refreshVersion);
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Returns true for only the first subscriber that claims the current Refresh request
        /// (so a page with many components only reloads once)
        /// </summary>
        public bool TryClaimRefresh()
        {
            var version = Volatile.Read(ref _refreshVersion);
            return Interlocked.Exchange(ref _claimedRefreshVersion, version) != version;
        }

        public string RewriteUrl(string url)
        {
            if (_appProvider != null) return _appProvider.RewriteUrl(url);
            else return url;
        }
    }
}
