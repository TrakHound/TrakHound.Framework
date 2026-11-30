import { NavLink, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router';
import { Readings } from './pages/Readings.jsx';
import { Summary } from './pages/Summary.jsx';
import { Notes } from './pages/Notes.jsx';

// Paths are relative to the App's route (the router's basename)
export function App() {
    return (
        <Routes>
            <Route element={<Layout />}>
                <Route index element={<Readings />} />
                <Route path="summary" element={<Summary />} />
                <Route path="notes" element={<Notes />} />
                <Route path="*" element={<NotFound />} />
            </Route>
        </Routes>
    );
}

function Layout() {
    return (
        <div className="react-example">
            <nav className="react-example-nav">
                <span className="react-example-brand">React Example</span>
                <NavLink to="/" end>Readings</NavLink>
                <NavLink to="/summary">Summary</NavLink>
                <NavLink to="/notes">Notes</NavLink>
            </nav>
            <Outlet />
        </div>
    );
}

function NotFound() {
    const location = useLocation();
    const navigate = useNavigate();

    return (
        <div className="react-example-page">
            <h3>Not Found</h3>
            <p>There is no page at <code>{location.pathname}</code>.</p>
            <button type="button" onClick={() => navigate('/')}>Go to Readings</button>
        </div>
    );
}
