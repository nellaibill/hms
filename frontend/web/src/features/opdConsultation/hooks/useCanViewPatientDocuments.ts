import { useAuth } from '@/features/auth/AuthContext';

/** Whether the signed-in user may see a patient's documents (the same permissions as
 * DocumentsController's reads, ADR-130) — the consultation's Uploads card is left out otherwise. */
export function useCanViewPatientDocuments(): boolean {
  const { hasPermission } = useAuth();
  return hasPermission('records-compliance.view') || hasPermission('patient-management.view');
}
