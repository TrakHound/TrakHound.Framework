import { useEffect, useState } from 'react';
import { useHost } from '../host.js';

const refreshInterval = 2000;

export function Readings() {
    const host = useHost();
    const [readings, setReadings] = useState(null);
    const [error, setError] = useState(null);

    useEffect(() => {
        let stopped = false;

        async function load() {
            try {
                const result = await host.getJson('readings', { take: '20' });
                if (!stopped) {
                    setReadings(result ?? []);
                    setError(null);
                }
            } catch (ex) {
                if (!stopped) setError(ex.message);
            }
        }

        load();
        const timer = setInterval(load, refreshInterval);
        return () => {
            stopped = true;
            clearInterval(timer);
        };
    }, [host]);

    const latest = readings?.[0];

    return (
        <div className="react-example-page">
            <h3>Simulated Sensor</h3>
            <p className="react-example-subtitle">Read by TrakHound.Example.Worker and served by TrakHound.Example.Api, refreshed every 2 seconds</p>

            {error && <div className="react-example-error">{error}</div>}

            <div className="react-example-card">
                <div className="react-example-label">Latest Reading</div>
                <div className="react-example-value">{latest ? latest.value.toFixed(2) : '--'}</div>
                <div>{latest ? formatTimestamp(latest.timestamp) : 'Waiting for the Worker..'}</div>
            </div>

            <h4>Recent Readings</h4>
            <table className="react-example-table">
                <thead>
                    <tr><th>Timestamp</th><th>Value</th></tr>
                </thead>
                <tbody>
                    {(readings ?? []).map((o) => (
                        <tr key={o.timestamp}><td>{formatTimestamp(o.timestamp)}</td><td>{o.value.toFixed(2)}</td></tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}

function formatTimestamp(timestamp) {
    return new Date(timestamp).toLocaleString();
}
