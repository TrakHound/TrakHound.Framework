import { createContext, useContext } from 'react';

// What the React code gets from the Blazor host page. It only reaches the Instance through the page (the signed-in user's Client),
// and navigates through Blazor (see TrakHoundBlazorRouter.jsx), so the Instance records each page view and keeps the App Connection.

export function createHost(dotNet, basePath) {
    return {
        // The App's absolute path (ex. "/example-react"), the basename for React Router. The App's route is relative to the
        // document's base (the Instance's root, which may have a path of its own)
        basename: new URL(basePath ? `${basePath.replace(/\/+$/, '')}/` : './', document.baseURI).pathname.replace(/\/+$/, '') || '/',

        // GET from the Example Api (path is relative to its route) and parse the JSON response
        async getJson(path, query) {
            const response = await dotNet.invokeMethodAsync('GetApi', path, query ?? {});
            if (response.statusCode >= 200 && response.statusCode < 300) {
                return response.content ? JSON.parse(response.content) : null;
            }
            throw new Error(response.content || (response.statusCode ? `${path} returned ${response.statusCode}` : `No response from ${path}`));
        },

        // Tells the Instance whether the page has unsaved changes, so it doesn't reload it after an App update
        setUnsavedChanges: (hasUnsavedChanges) => {
            dotNet.invokeMethodAsync('SetUnsavedChanges', hasUnsavedChanges).catch(() => { });
        }
    };
}

export const HostContext = createContext(null);

export function useHost() {
    return useContext(HostContext);
}
