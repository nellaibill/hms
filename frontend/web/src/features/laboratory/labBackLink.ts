import { useLocation } from 'react-router-dom';

/**
 * Where a lab page's Back button goes. A page opened from the Laboratory Workflow, the worklist
 * (with its filters) or Central Laboratory goes back there, not to one fixed page: a link passes
 * this as its router state, and the page falls back to its usual parent when opened any other
 * way (a bookmark, the patient's page).
 */
export interface LabBackLink {
  backTo: string;
  backLabel: string;
}

export const LAB_WORKFLOW_BACK: LabBackLink = { backTo: '/diagnostics/lab/dashboard', backLabel: 'Back to Laboratory Workflow' };
export const CENTRAL_LAB_BACK: LabBackLink = { backTo: '/diagnostics/lab', backLabel: 'Back to Central Laboratory' };

export function useLabBackLink(fallback: LabBackLink): LabBackLink {
  const state = useLocation().state as Partial<LabBackLink> | null;
  // Only lab pages: router state is per history entry and could carry anything.
  return state?.backTo?.startsWith('/diagnostics/lab') && state.backLabel ? { backTo: state.backTo, backLabel: state.backLabel } : fallback;
}
