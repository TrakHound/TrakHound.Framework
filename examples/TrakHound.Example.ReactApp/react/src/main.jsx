import { App } from './App.jsx';
import { TrakHoundBlazorRouter, getCurrentLocation } from './TrakHoundBlazorRouter.jsx';
import { HostContext, createHost } from './host.js';
import { createRoot } from 'react-dom/client';
import './app.css';

// The Blazor host page (Pages/Index.razor) imports this module and calls these functions.
// Blazor owns the URL: after each navigation in the App, the page calls update and the router renders the new location.

const roots = new Map();

export function mount(element, dotNet, state) {
    const root = createRoot(element);
    const host = createHost(dotNet, state.basePath);
    roots.set(element, { root, host });
    render(element);
}

export function update(element) {
    render(element);
}

export function unmount(element) {
    const entry = roots.get(element);
    if (entry) {
        roots.delete(element);
        entry.root.unmount();
    }
}

function render(element) {
    const entry = roots.get(element);
    if (entry) {
        entry.root.render(
            <HostContext.Provider value={entry.host}>
                <TrakHoundBlazorRouter basename={entry.host.basename} location={getCurrentLocation()}>
                    <App />
                </TrakHoundBlazorRouter>
            </HostContext.Provider>
        );
    }
}
