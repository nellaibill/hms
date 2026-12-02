import { Link } from 'react-router-dom';
import { formatCurrency, formatShortInvoiceNumber } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatReportDate } from '@/lib/reportDateRange';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import { DEFAULT_PROFIT_LABELS, displayedCost, displayedProfit, roundToPaise, type HiddenProfitColumns, type ProfitLabels, type ProfitReportRow } from '../profitReport';
import { PatientNameLink } from '@/components/PatientNameLink';

interface ProfitTableProps {
  rows: ProfitReportRow[];
  /** Column headings for cost/profit — OP Report passes OP_REPORT_PROFIT_LABELS (ADR-124). */
  labels?: ProfitLabels;
  /** Columns to leave out — OP Report drops the ones its filters already fix (ADR-126). */
  hidden?: HiddenProfitColumns;
  /** Show the doctor's share and running cost that make up the cost (the Radiology report, ADR-140). */
  showCostSplit?: boolean;
  /** OP Report puts Discount after the shares (ADR-165): Charge = the shares + the discount. */
  discountLast?: boolean;
}

/** "—" in the Discount column means none was given; "—" for cost/profit/margin means unknown (Pharmacy, a Laboratory package, or a service
 * never costed) — never rendered as ₹0 or 0%, which would misreport it as confirmed free. */
function formatMaybeCurrency(value: number | null): string {
  return value === null ? '—' : formatCurrency(value);
}

export function ProfitTable({ rows, labels = DEFAULT_PROFIT_LABELS, hidden = {}, showCostSplit = false, discountLast = false }: ProfitTableProps) {
  const discountHeader = <th className="px-4 py-2.5 text-right">Discount</th>;
  return (
    <div className="overflow-x-auto rounded-lg border border-border">
      {/* 1250px with every column; each hidden one frees about 100px. */}
      <table className="w-full text-sm" style={{ minWidth: 1250 + (showCostSplit ? 200 : 0) - 100 * Object.values(hidden).filter(Boolean).length }}>
        <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
          <tr>
            {!hidden.date && <th className="px-4 py-2.5">Date</th>}
            <th className="px-4 py-2.5">Invoice</th>
            <th className="px-4 py-2.5">Patient</th>
            {!hidden.type && <th className="px-4 py-2.5">Type</th>}
            <th className="px-4 py-2.5">Service</th>
            {!hidden.department && <th className="px-4 py-2.5">Department</th>}
            {!hidden.consultant && <th className="px-4 py-2.5">Consultant</th>}
            <th className="px-4 py-2.5 text-right">Qty</th>
            <th className="px-4 py-2.5 text-right">Charge</th>
            {!discountLast && discountHeader}
            {!hidden.revenue && <th className="px-4 py-2.5 text-right">Revenue</th>}
            {showCostSplit && <th className="px-4 py-2.5 text-right">Doctor&apos;s share</th>}
            {showCostSplit && !hidden.runningCost && <th className="px-4 py-2.5 text-right">Running cost</th>}
            {!hidden.cost && <th className="px-4 py-2.5 text-right">{labels.cost}</th>}
            <th className="px-4 py-2.5 text-right">{labels.profit}</th>
            {discountLast && discountHeader}
            {!hidden.margin && <th className="px-4 py-2.5 text-right">Margin</th>}
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {rows.map((row) => {
            const profit = displayedProfit(row, labels);
            // A scan's reporting doctor isn't the billed consultant, so OP Report's Consultant Cost
            // leaves the share out; its Hospital Cost says what came off instead (ADR-166).
            const scanDoctorShare = labels.hospitalShare && !showCostSplit && row.billingType === 'Radiology' && row.doctorShare ? row.doctorShare : 0;
            const discountCell = (
              <td className={`px-4 py-3 text-right ${row.discount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>
                {row.discount > 0 ? `−${formatCurrency(row.discount)}` : '—'}
              </td>
            );
            return (
            <tr key={row.id} className="hover:bg-muted/30">
              {!hidden.date && (
                <td className="px-4 py-3 font-mono text-xs text-muted-foreground">{formatReportDate(row.date)}</td>
              )}
              <td className="px-4 py-3">
                <Link to={`/finance/accounts/${row.invoiceId}`} title={row.invoiceNumber} className="font-mono text-xs text-primary hover:underline">
                  {row.invoiceNumber ? formatShortInvoiceNumber(row.invoiceNumber) : row.invoiceId}
                </Link>
              </td>
              <td className="px-4 py-3">
                <PatientNameLink patientId={row.patientId} className="font-normal">
                  {row.patientName}
                </PatientNameLink>
              </td>
              {!hidden.type && <td className="px-4 py-3 text-muted-foreground">{row.billingType}</td>}
              <td className="px-4 py-3 text-muted-foreground">{row.serviceLabel}</td>
              {!hidden.department && <td className="px-4 py-3 text-muted-foreground">{resolveRecordLabel('department', row.departmentId)}</td>}
              {!hidden.consultant && <td className="px-4 py-3 text-muted-foreground">{resolveRecordLabel('consultant', row.billedConsultantId)}</td>}
              <td className="px-4 py-3 text-right text-muted-foreground">{row.quantity}</td>
              <td className={`px-4 py-3 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(row.charge)}</td>
              {!discountLast && discountCell}
              {!hidden.revenue && <td className="px-4 py-3 text-right font-medium text-foreground">{formatCurrency(row.revenue)}</td>}
              {showCostSplit && <td className="px-4 py-3 text-right text-muted-foreground">{formatMaybeCurrency(row.doctorShare ?? null)}</td>}
              {showCostSplit && !hidden.runningCost && (
                <td className="px-4 py-3 text-right text-muted-foreground">{formatMaybeCurrency(row.runningCost ?? null)}</td>
              )}
              {!hidden.cost && (
                <td className="px-4 py-3 text-right text-muted-foreground">
                  {formatMaybeCurrency(displayedCost(row, labels))}
                  {row.costDiscount > 0 && displayedCost(row, labels) !== null && (
                    // ADR-113: the consultant's share takes the same percentage off as the fee. Worded
                    // so it reads on its own: which share, and how much of which discount (ADR-165).
                    <div
                      className="whitespace-nowrap text-xs"
                      title={`The ${formatCurrency(row.discount)} discount comes off the consultant's share and the hospital's part by the same percentage: ${formatCurrency(row.costDiscount)} from the consultant's ${formatCurrency((row.cost ?? 0) + row.costDiscount)}, ${formatCurrency(roundToPaise(row.discount - row.costDiscount))} from the hospital.`}
                    >
                      {formatCurrency((row.cost ?? 0) + row.costDiscount)} − {formatCurrency(row.costDiscount)} of the {formatCurrency(row.discount)} discount
                    </div>
                  )}
                </td>
              )}
              <td className={`px-4 py-3 text-right font-medium ${profit === null ? 'text-muted-foreground' : profit < 0 ? 'text-destructive' : 'text-success'}`}>
                {formatMaybeCurrency(profit)}
                {scanDoctorShare > 0 && <div className="whitespace-nowrap text-xs font-normal text-muted-foreground">after {formatCurrency(scanDoctorShare)} doctor&apos;s share</div>}
              </td>
              {discountLast && discountCell}
              {!hidden.margin && (
                <td className={`px-4 py-3 text-right ${row.marginPercent === null ? 'text-muted-foreground' : row.marginPercent < 0 ? 'text-destructive' : 'text-success'}`}>
                  {row.marginPercent === null ? '—' : `${row.marginPercent}%`}
                </td>
              )}
            </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
