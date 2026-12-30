import type { OpdTokenQueue } from '@hms/shared';
import { cn } from '@/lib/utils';

interface OpdTokenBadgeProps {
  /** "R-3" / "P-1" — null until the consultation fee is paid, and on visits from before tokens. */
  label?: string | null;
  queue?: OpdTokenQueue | null;
  className?: string;
}

/**
 * A consultation line's OPD token (ADR-199): each consultant numbers Regular and Priority
 * patients separately every day. Priority stands out in red, as its consultation type does
 * (ADR-184); a line with no token yet shows "—".
 */
export function OpdTokenBadge({ label, queue, className }: OpdTokenBadgeProps) {
  if (!label) {
    return (
      <span className={cn('text-muted-foreground', className)} title="No token yet — given when the consultation fee is paid">
        —
      </span>
    );
  }

  const priority = queue === 'Priority';
  return (
    <span
      className={cn(
        'inline-flex min-w-[2.75rem] items-center justify-center rounded-md border px-2 py-0.5 font-mono text-sm font-semibold tabular-nums',
        priority ? 'border-transparent bg-destructive text-destructive-foreground' : 'border-border bg-background text-foreground',
        className,
      )}
      title={priority ? `Priority token ${label}` : `Regular token ${label}`}
    >
      {label}
    </span>
  );
}
