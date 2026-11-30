import { useState } from 'react';

const minutes = 10;

export function Summary({ host }) {
    const [summary, setSummary] = useState(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);

    async function summarize() {
        setBusy(true);
        try {
            setSummary(await host.getJson('summary', { minutes: String(minutes) }));
            setError(null);
        } catch (ex) {
            setError(ex.message);
        }
        setBusy(false);
    }

    return (
        <div className="react-example-page">
            <h3>Summary</h3>
            <p className="react-example-subtitle">The last {minutes} minutes of readings, from TrakHound.Example.Function (run by the Api)</p>

            {error && <div className="react-example-error">{error}</div>}

            <div className="react-example-card">
                {summary ? (
                    <div className="react-example-summary">
                        <span>Count</span><span>{summary.count}</span>
                        <span>Minimum</span><span>{summary.minimum}</span>
                        <span>Maximum</span><span>{summary.maximum}</span>
                        <span>Average</span><span>{summary.average}</span>
                    </div>
                ) : (
                    <div>No summary yet</div>
                )}
                <div>
                    <button type="button" onClick={summarize} disabled={busy}>{busy ? 'Summarizing..' : 'Summarize'}</button>
                </div>
            </div>
        </div>
    );
}
