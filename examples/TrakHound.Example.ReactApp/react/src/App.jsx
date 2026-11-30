import { Readings } from './pages/Readings.jsx';
import { Summary } from './pages/Summary.jsx';
import { Notes } from './pages/Notes.jsx';

const pages = [
    { path: '', title: 'Readings', component: Readings },
    { path: 'summary', title: 'Summary', component: Summary },
    { path: 'notes', title: 'Notes', component: Notes }
];

export function App({ host, path }) {
    const page = pages.find((o) => o.path === path);
    const Page = page?.component;

    return (
        <div className="react-example">
            <nav className="react-example-nav">
                <span className="react-example-brand">React Example</span>
                {pages.map((o) => (
                    <a key={o.path} href={host.link(o.path)} aria-current={o === page ? 'page' : undefined}>{o.title}</a>
                ))}
            </nav>

            {Page ? <Page host={host} /> : <NotFound host={host} path={path} />}
        </div>
    );
}

function NotFound({ host, path }) {
    return (
        <div className="react-example-page">
            <h3>Not Found</h3>
            <p>There is no page at <code>{path}</code>.</p>
            <button type="button" onClick={() => host.navigate('')}>Go to Readings</button>
        </div>
    );
}
