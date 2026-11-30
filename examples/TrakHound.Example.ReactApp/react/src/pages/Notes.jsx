import { useEffect, useState } from 'react';
import { useHost } from '../host.js';

// Notes are kept in the browser. The page shows how a React page declares unsaved changes to the Instance
const storageKey = 'trakhound.example.react.notes';

export function Notes() {
    const host = useHost();
    const [saved, setSaved] = useState(readNotes);
    const [draft, setDraft] = useState(saved);
    const dirty = draft !== saved;

    useEffect(() => {
        host.setUnsavedChanges(dirty);
    }, [host, dirty]);

    function save() {
        writeNotes(draft);
        setSaved(draft);
    }

    return (
        <div className="react-example-page">
            <h3>Notes</h3>
            <p className="react-example-subtitle">While there are unsaved changes, App Connections shows this page as having them, so the Instance doesn't reload it</p>

            <textarea className="react-example-notes" value={draft} onChange={(e) => setDraft(e.target.value)} rows={8} />
            <div className="react-example-actions">
                <button type="button" onClick={save} disabled={!dirty}>Save</button>
                <button type="button" onClick={() => setDraft(saved)} disabled={!dirty}>Discard</button>
                <span>{dirty ? 'Unsaved changes' : 'Saved'}</span>
            </div>
        </div>
    );
}

function readNotes() {
    try {
        return localStorage.getItem(storageKey) ?? '';
    } catch {
        return '';
    }
}

function writeNotes(value) {
    try {
        localStorage.setItem(storageKey, value);
    } catch {
        // Storage can be blocked (ex. a private window)
    }
}
