import { createRoot } from 'react-dom/client';
import { App } from './App.jsx';
import { createHost } from './host.js';
import './app.css';

// The Blazor host page (Pages/Index.razor) imports this module and calls these functions.
// It owns the route: each navigation updates the same React root with the new path.

const roots = new Map();

export function mount(element, dotNet, state) {
    const root = createRoot(element);
    const host = createHost(dotNet, state.basePath);
    roots.set(element, { root, host });
    render(element, state);
}

export function update(element, state) {
    render(element, state);
}

export function unmount(element) {
    const entry = roots.get(element);
    if (entry) {
        roots.delete(element);
        entry.root.unmount();
    }
}

function render(element, state) {
    const entry = roots.get(element);
    if (entry) entry.root.render(<App host={entry.host} path={state.path} />);
}
