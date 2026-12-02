import { cn } from '@/lib/utils';

/** Profit % with a small green bar, the way Settings → Price List shows a service's profit
 * (ADR-163). "—" when the cost isn't known; a loss reads in red with an empty bar. */
export function ProfitPercentBar({
  percent,
  print = false,
}: {
  percent: number | null;
  print?: boolean;
}) {
  if (percent === null)
    return <span className={print ? undefined : 'text-muted-foreground'}>—</span>;
  const loss = percent < 0;
  const width = `${Math.max(0, Math.min(100, percent))}%`;
  return (
    <span className="inline-flex items-center justify-end gap-2">
      <span className={cn('tabular-nums', !print && (loss ? 'text-destructive' : 'text-success'))}>
        {percent}%
      </span>
      <span
        aria-hidden="true"
        className={cn(
          'inline-block h-1.5 w-14 overflow-hidden rounded-full',
          print ? 'border border-gray-400' : 'bg-success/15',
        )}
      >
        <span
          className={cn('block h-full rounded-full', print ? 'bg-gray-700' : 'bg-success')}
          style={{ width }}
        />
      </span>
    </span>
  );
}
