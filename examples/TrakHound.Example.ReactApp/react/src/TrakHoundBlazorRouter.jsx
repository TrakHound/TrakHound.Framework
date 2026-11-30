import { useMemo } from 'react';
import { Router, createPath } from 'react-router';

// A React Router that Blazor drives. Blazor owns the URL: <Link>, <NavLink> and useNavigate() call Blazor.navigateTo,
// so each navigation is a Blazor navigation (a page view in App Metrics), and the host page renders the new location here.
// <Routes>, useParams, useSearchParams and useLocation work as usual. Data routers (createBrowserRouter, loaders, actions)
// and navigation state (navigate(to, { state })) aren't supported.

export function TrakHoundBlazorRouter({ basename, location, children }) {
    const navigator = useMemo(() => ({
        // React Router passes paths that already start with the basename
        createHref: (to) => createPath(to),
        encodeLocation: (to) => to,
        push: (to) => navigate(to, false),
        replace: (to) => navigate(to, true),
        go: (delta) => window.history.go(delta)
    }), []);

    return (
        <Router basename={basename} location={location} navigator={navigator}>
            {children}
        </Router>
    );
}

function navigate(to, replace) {
    const path = typeof to === 'string' ? to : createPath(to);
    window.Blazor.navigateTo(path, { replaceHistoryEntry: replace });
}

// The browser's current location, which Blazor has already changed when it tells the host page about a navigation
export function getCurrentLocation() {
    const { pathname, search, hash } = window.location;
    return { pathname, search, hash, state: null, key: `${pathname}${search}${hash}` };
}
