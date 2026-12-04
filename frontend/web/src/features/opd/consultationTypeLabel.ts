/**
 * ADR-184: the OPD Patient List shows a consultation type by its kind only — Regular, Priority,
 * Emergency or Review — not its full name ("Doctor's Consultation (In-house) - Priority",
 * "Emergency / Casualty Doctor's Consultation"). In-house and Visiting read the same. A type that
 * is none of these ("Doctor's Consultation - Others / On-call") shows "On-call", and any other
 * name shows as it is. Priority is the one the front desk must spot, so it is flagged.
 */
export function consultationTypeLabel(name: string | null | undefined): { label: string; priority: boolean } | null {
  if (!name) return null;
  const lower = name.toLowerCase();
  if (lower.includes('priority')) return { label: 'Priority', priority: true };
  if (lower.includes('emergency') || lower.includes('casualty')) return { label: 'Emergency', priority: false };
  if (lower.includes('review')) return { label: 'Review', priority: false };
  if (lower.includes('regular')) return { label: 'Regular', priority: false };
  if (lower.includes('on-call') || lower.includes('on call')) return { label: 'On-call', priority: false };
  return { label: name, priority: false };
}
