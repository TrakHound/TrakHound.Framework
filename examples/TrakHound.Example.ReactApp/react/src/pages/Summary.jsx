import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useHost } from '../host.js';

const periods = [5, 10, 30];
const defaultMinutes = 10;

export function Summary() {
    const host = useHost();

    // The period is in the query (ex. summary?minutes=30), so it's kept in the link and in the browser's history
    const [searchParams] = useSearchParams();
    const minutes = periods.includes(Number(searchParams.get('minutes'))) ? Number(searchParams.get('minutes')) : defaultMinutes;

    const [summary, setSummary] = useState(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);

    async function summarize() {
        setBusy(true);
        try {
            setSummary({ minutes, values: await host.getJson('summary', { minutes: String(minutes) }) });
            setError(null);
        } catch (ex) {
            setError(ex.message);
        }
        setBusy(false);
    }

    return (
        <div className="react-example-page">
            <h3>Summary</h3>
            <p className="react-example-subtitle">The recent readings, from TrakHound.Example.Function (run by the Api)</p>

            <div className="react-example-periods">
                {periods.map((o) => (
                    <Link key={o} to={`?minutes=${o}`} aria-current={o === minutes ? 'true' : undefined}>{o} minutes</Link>
                ))}
            </div>

            {error && <div className="react-example-error">{error}</div>}

            <div className="react-example-card">
                {summary?.minutes === minutes ? (
                    <div className="react-example-summary">
                        <span>Count</span><span>{summary.values.count}</span>
                        <span>Minimum</span><span>{summary.values.minimum}</span>
                        <span>Maximum</span><span>{summary.values.maximum}</span>
                        <span>Average</span><span>{summary.values.average}</span>
                    </div>
                ) : (
                    <div>No summary of the last {minutes} minutes yet</div>
                )}
                <div>
                    <button type="button" onClick={summarize} disabled={busy}>{busy ? 'Summarizing..' : 'Summarize'}</button>
                </div>
            </div>
        </div>
    );
}
