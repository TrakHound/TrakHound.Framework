// What the React code gets from the Blazor host page. It only reaches the Instance through the page (the signed-in user's Client),
// and navigates through Blazor, so the Instance records each page view and keeps the App Connection.

export function createHost(dotNet, basePath) {
    const link = (path) => joinPath(basePath, path);

    return {
        // A path in the App ("" is its first page), for links. Blazor handles the clicks on them, like any link in an App
        link,

        navigate: (path) => window.Blazor.navigateTo(link(path)),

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

function joinPath(basePath, path) {
    const base = (basePath ?? '').replace(/\/+$/, '');
    const relative = (path ?? '').replace(/^\/+/, '');
    if (!base) return relative || './';
    return relative ? `${base}/${relative}` : base;
}
