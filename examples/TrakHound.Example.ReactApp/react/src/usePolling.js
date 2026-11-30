import { useEffect } from 'react';

const maxRetryInterval = 30000;

// Calls load every interval while the page is visible, one call at a time (the next one is scheduled once the last one finishes).
// After a failure (ex. the Blazor connection is down, so the host page doesn't answer) it waits longer each time, up to 30 seconds,
// instead of calling the host page every interval while Blazor reconnects. load must throw when it fails.
export function usePolling(load, interval) {
    useEffect(() => {
        let stopped = false;
        let running = false;
        let timer = null;
        let failures = 0;

        async function run() {
            timer = null;
            // A hidden tab stops polling until it's shown again (browsers also throttle the timers of hidden tabs)
            if (stopped || document.visibilityState === 'hidden') return;

            running = true;
            try {
                await load();
                failures = 0;
            } catch {
                failures++;
            }
            running = false;

            if (!stopped) {
                const delay = failures ? Math.min(interval * 2 ** failures, maxRetryInterval) : interval;
                timer = setTimeout(run, delay);
            }
        }

        function visibilityChanged() {
            if (document.visibilityState === 'visible' && !running && !timer) run();
        }

        document.addEventListener('visibilitychange', visibilityChanged);
        run();

        return () => {
            stopped = true;
            clearTimeout(timer);
            document.removeEventListener('visibilitychange', visibilityChanged);
        };
    }, [load, interval]);
}
