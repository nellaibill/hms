import type { ReactNode } from 'react';

/** One labelled value on the read-only discharge summary; a dash when it is blank. */
export function SummaryDetail({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <p className="text-xs font-medium uppercase tracking-wide text-muted-foreground">{label}</p>
      <p className="mt-1 whitespace-pre-wrap text-sm text-foreground">{value || '—'}</p>
    </div>
  );
}
