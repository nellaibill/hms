import { Navigate, useLocation } from 'react-router-dom';

/** '/diagnostics/lab/worklist' — the old full worklist. The Laboratory Workflow page is the lab's
 * list now (ADR-219), so a bookmark here opens it, keeping any search and filters. */
export default function LabWorklistPage() {
  const { search } = useLocation();
  return <Navigate to={`/diagnostics/lab/dashboard${search}`} replace />;
}
