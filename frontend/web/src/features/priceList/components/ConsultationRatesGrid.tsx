import { Fragment } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { formatRupees } from '@/features/diagnostics/tariff';
import { CONSULTATIONS_TAB_BACK } from '../priceListBackLink';
import type { ConsultantRow, ConsultationTypeColumn } from '../priceListRows';

interface ConsultationRatesGridProps {
  columns: ConsultationTypeColumn[];
  rows: ConsultantRow[];
  canEdit: boolean;
  /** What the hospital keeps and its % — the Super Admin's only (ADR-157); a receptionist sees
   * the hospital charge and the doctor's charge (ADR-174). */
  showHospitalShare: boolean;
  /** Opens the charges dialog for a consultant (shown when canEdit). */
  onEdit?: (consultantId: string) => void;
}

/**
 * The Price List's Consultations tab (ADR-140): every consultant against every consultation
 * type — the doctor's charge, then what the hospital keeps (hospital charge − doctor's charge)
 * and its share of the hospital charge. Read-only; charges are edited on the consultant's page.
 */
export function ConsultationRatesGrid({ columns, rows, canEdit, showHospitalShare, onEdit }: ConsultationRatesGridProps) {
  const showEdit = canEdit && Boolean(onEdit);
  if (rows.length === 0) {
    return <p className="px-4 py-10 text-center text-sm text-muted-foreground">No active consultants.</p>;
  }

  const groups = (['In-house', 'Visiting'] as const).map((group) => ({ group, rows: rows.filter((row) => row.group === group) })).filter((group) => group.rows.length > 0);

  return (
    <>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[960px] border-collapse text-sm">
          <thead>
            <tr className="border-b border-border bg-muted/50 text-left align-bottom text-xs font-semibold text-foreground">
              <th scope="col" className="min-w-[200px] px-4 py-2.5">
                Consultant
              </th>
              {columns.map((column) => (
                <th key={column.id} scope="col" className="px-3 py-2.5">
                  {column.name}
                  <span className="mt-0.5 block font-normal text-muted-foreground">{column.amount !== null ? formatRupees(column.amount) : 'No fixed rate'}</span>
                </th>
              ))}
              {showEdit && (
                <th scope="col" className="px-3 py-2.5">
                  <span className="sr-only">Edit</span>
                </th>
              )}
            </tr>
          </thead>
          <tbody>
            {groups.map(({ group, rows: groupRows }) => (
              <Fragment key={group}>
                <tr className="bg-amber-50 dark:bg-amber-950/30">
                  <th scope="colgroup" colSpan={columns.length + (showEdit ? 2 : 1)} className="px-4 py-2 text-left text-xs font-bold uppercase tracking-wide text-amber-900 dark:text-amber-200">
                    {group} · {groupRows.length}
                  </th>
                </tr>
                {groupRows.map((row) => (
                  <tr key={row.id} className="border-b border-border align-top last:border-0">
                    <th scope="row" className="px-4 py-2.5 text-left font-medium">
                      {canEdit ? (
                        <Link to={`/admin/masters/consultant/${row.id}/edit`} state={CONSULTATIONS_TAB_BACK} className="text-primary hover:underline">
                          {row.name}
                        </Link>
                      ) : (
                        row.name
                      )}
                    </th>
                    {row.cells.map((cell) => (
                      <td key={cell.typeId} className="px-3 py-2.5">
                        {!cell.offered ? (
                          <>
                            <span aria-hidden="true" className="text-muted-foreground">
                              —
                            </span>
                            <span className="sr-only">Not offered</span>
                          </>
                        ) : cell.doctorCharge === null ? (
                          <span className="rounded-md border border-dashed border-amber-500 px-2 py-0.5 text-xs font-semibold text-amber-900 dark:text-amber-200">
                            Charge not set
                          </span>
                        ) : (
                          <>
                            <span className="block font-semibold tabular-nums">{formatRupees(cell.doctorCharge)}</span>
                            {cell.ownHospitalCharge !== null && (
                              <span className="block text-xs tabular-nums text-muted-foreground" title="This doctor's own hospital charge for this type (ADR-201)">
                                Fee {formatRupees(cell.ownHospitalCharge)}
                              </span>
                            )}
                            {showHospitalShare && cell.hospitalKeeps !== null && (
                              <span className="block text-xs tabular-nums text-blue-900 dark:text-blue-200">
                                Hospital {formatRupees(cell.hospitalKeeps)}
                                {cell.percent !== null ? ` · ${cell.percent}%` : ''}
                              </span>
                            )}
                          </>
                        )}
                      </td>
                    ))}
                    {showEdit && (
                      <td className="px-3 py-2">
                        <Button type="button" variant="outline" size="sm" aria-label={`Edit charges for ${row.name}`} onClick={() => onEdit?.(row.id)}>
                          Edit
                        </Button>
                      </td>
                    )}
                  </tr>
                ))}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>
      <p className="flex flex-wrap gap-x-5 gap-y-1 border-t border-border px-4 py-3 text-xs text-muted-foreground">
        <span>{showHospitalShare ? "Each cell: the doctor's charge, then what the hospital keeps." : "Each cell: the doctor's charge. Under each type: the hospital charge."}</span>
        <span>— not offered</span>
        <span>Charge not set = offered, no charge yet</span>
      </p>
    </>
  );
}
