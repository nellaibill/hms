import { ArrowRight, Loader2 } from 'lucide-react';
import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { Card, CardContent } from '@/components/ui/card';
import { formatCurrency, useInvoicesSinceQuery } from '@/features/billing';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { useMasterOptionsQuery } from '@/features/masters';
import { accountsPath, getProfitRows, onlyOpAccountBillings } from '@/features/reports';
import { groupProfit, profitPercent, sumProfit } from '@/features/reports/profitView';
import { getTodayRange } from '../frontDeskToday';

/**
 * Today's OP and Emergency profit by charge head (ADR-142, ADR-146) — amount, the doctors' share and the
 * hospital's profit (no revenue or running cost, ADR-158) for Consultation, Radiology, Lab and the rest, worked out the same way
 * as the Profit Report it links to (profitView.ts, ADR-163); a scan's reporting doctor's share counts as a doctor's share. Fetches
 * only today's bills.
 */
export function TodayProfitCard() {
  const today = useMemo(() => getTodayRange(), []);
  // Report lines are dated by their day in India, as on OP Report (ADR-147): fetch from midnight IST.
  const { data: bills, isPending } = useInvoicesSinceQuery(today.from);

  const { data: diagnosticTestOptions } = useMasterOptionsQuery('diagnosticTest');
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');
  const { data: consultationTypeOptions } = useMasterOptionsQuery('consultationType');
  const { services: radiologyServices } = useDiagnosticServices('Radiology');
  const { services: laboratoryServices } = useDiagnosticServices('Laboratory');
  const diagnosticPackages = usePrimeDiagnosticPackageCache();

  const report = useMemo(
    () => {
      const rows = getProfitRows(onlyOpAccountBillings(bills ?? []), { from: today.date, to: today.date });
      return { byHead: groupProfit(rows, 'head'), total: sumProfit(rows) };
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the priming hooks' data is what makes the cost resolvers' answers change
    [bills, today, diagnosticTestOptions, consultantOptions, consultationTypeOptions, radiologyServices, laboratoryServices, diagnosticPackages],
  );
  const percent = profitPercent(report.total);

  return (
    <Card>
      <CardContent className="flex flex-col gap-4 p-5">
        {/* No Revenue or Running cost (ADR-158). */}
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
          <Figure label="Amount" value={formatCurrency(report.total.charge)} />
          <Figure label="Doctors' share" value={formatCurrency(report.total.doctorShare)} />
          <Figure label="Hospital profit" value={formatCurrency(report.total.profit)} hint={percent === null ? undefined : `${percent}%`} emphasis />
        </div>

        {isPending ? (
          <p className="flex items-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Loading today&apos;s bills…
          </p>
        ) : report.byHead.length === 0 ? (
          <p className="text-sm text-muted-foreground">No OP or Emergency bills yet today.</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[440px] text-sm">
              <thead>
                <tr className="border-b border-border text-left text-xs text-muted-foreground">
                  <th scope="col" className="py-2 pr-3 font-medium">Charge head</th>
                  <th scope="col" className="px-3 py-2 text-right font-medium">Amount</th>
                  <th scope="col" className="px-3 py-2 text-right font-medium">Doctors&apos; share</th>
                  <th scope="col" className="py-2 pl-3 text-right font-medium">Hospital profit</th>
                </tr>
              </thead>
              <tbody>
                {report.byHead.map((head) => (
                  <tr key={head.key} className="border-b border-border/60 last:border-0">
                    <th scope="row" className="py-2 pr-3 text-left font-medium">
                      {head.label}
                      <span className="ml-1.5 text-xs font-normal text-muted-foreground">· {head.figures.lines}</span>
                    </th>
                    <td className="px-3 py-2 text-right tabular-nums">{formatCurrency(head.figures.charge)}</td>
                    <td className="px-3 py-2 text-right tabular-nums text-muted-foreground">{head.figures.doctorShare > 0 ? formatCurrency(head.figures.doctorShare) : '—'}</td>
                    <td className="py-2 pl-3 text-right font-semibold tabular-nums text-success">{formatCurrency(head.figures.profit)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {report.total.notCostedRevenue > 0 && (
          <p className="text-xs text-muted-foreground">{formatCurrency(report.total.notCostedRevenue)} billed today has no cost set yet and isn&apos;t in the profit.</p>
        )}

        <Link to={accountsPath('op', 'reports/day-wise')} className="inline-flex items-center gap-1 self-start text-sm font-medium text-primary hover:underline">
          Open Profit Report
          <ArrowRight aria-hidden="true" className="h-4 w-4" />
        </Link>
      </CardContent>
    </Card>
  );
}

function Figure({ label, value, hint, emphasis = false }: { label: string; value: string; hint?: string; emphasis?: boolean }) {
  return (
    <div className="flex flex-col gap-0.5 rounded-lg bg-muted/60 px-3 py-2">
      <span className="text-xs text-muted-foreground">{label}</span>
      <span className={emphasis ? 'text-lg font-semibold text-success' : 'text-lg font-semibold text-foreground'}>
        {value}
        {hint && <span className="ml-1.5 text-xs font-normal text-muted-foreground">{hint}</span>}
      </span>
    </div>
  );
}
