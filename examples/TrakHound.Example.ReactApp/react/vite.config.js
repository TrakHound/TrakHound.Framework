import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Builds one ES module (wwwroot/js/react-app.mjs) that the Blazor host page imports, and its stylesheet (wwwroot/css/react-app.css).
// The module is .mjs because the Instance adds every .js file in an App's wwwroot to its pages as a classic script.
// It's an app build with a JS entry (not a library build), so it's minified and keeps the entry's exports.
export default defineConfig({
    plugins: [react()],
    build: {
        outDir: '../wwwroot',
        emptyOutDir: false,
        copyPublicDir: false,
        modulePreload: false,
        rollupOptions: {
            input: 'src/main.jsx',
            preserveEntrySignatures: 'exports-only',
            output: {
                entryFileNames: 'js/react-app.mjs',
                assetFileNames: 'css/react-app[extname]'
            }
        }
    }
});
