import { Calculator, FlaskConical } from 'lucide-react';
import { Fragment, useMemo, useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { cn } from '@/lib/utils';
import { flagFor, formatResult, parseResult, type PatientRangeContext, type ResultRowSpec, type TemplateMatch } from '../resultTemplates';
import type { LabOrderItem, LabResultFlag, SaveOrderResultsRequest } from '../types';
import { LabStatusBadge } from './LabStatusBadge';

/** Every status an item can take results from in the result-entry-only flow (ADR-206): the
 * backend runs any collect / receive / start-processing step the item has not been through. */
const ENTERABLE_STATUSES: LabOrderItem['status'][] = [
  'PendingCollection',
  'Collected',
  'Received',
  'Processing',
  'ResultEntryInProgress',
  'CorrectionRequired',
];

interface FormRow {
  spec: ResultRowSpec;
  item: LabOrderItem;
  editable: boolean;
}

interface TemplateResultEntryFormProps {
  match: TemplateMatch;
  patient: PatientRangeContext;
  canEnter: boolean;
  isSaving: boolean;
  isSubmitting: boolean;
  onSave: (request: SaveOrderResultsRequest) => void;
  onSaveAndSubmit: (request: SaveOrderResultsRequest) => void;
}

function savedValue(item: LabOrderItem, label: string): string {
  return item.parameters.find((parameter) => parameter.parameterName === label)?.resultValue ?? '';
}

function flagLetter(flag: LabResultFlag | null): string {
  if (flag === 'High') return 'H';
  if (flag === 'Low') return 'L';
  return '';
}

/**
 * One form for a whole test template (e.g. the Liver Function Test's seven billed tests): the
 * technician types the results in one place, with each line's unit and reference range already
 * filled in, calculated lines worked out as they type, and H / L marked against the patient's
 * range. Lines are saved against the billed item they belong to — the order and its items are
 * the same ones the existing per-test form uses.
 */
export function TemplateResultEntryForm({ match, patient, canEnter, isSaving, isSubmitting, onSave, onSaveAndSubmit }: TemplateResultEntryFormProps) {
  const { template, entries } = match;

  const rows: FormRow[] = useMemo(
    () =>
      entries.flatMap(({ item, member }) =>
        member.rows.map((spec) => ({ spec, item, editable: canEnter && ENTERABLE_STATUSES.includes(item.status) })),
      ),
    [entries, canEnter],
  );
  const keysInForm = useMemo(() => new Set(rows.map((row) => row.spec.key)), [rows]);
  const isAuto = (spec: ResultRowSpec) => Boolean(spec.calc && spec.calc.inputs.every((key) => keysInForm.has(key)));

  const [typed, setTyped] = useState<Record<string, string>>(() =>
    Object.fromEntries(rows.map((row) => [row.spec.key, savedValue(row.item, row.spec.label)])),
  );

  // Rows are in template order, so a calculation's inputs (including another calculation, as
  // A/G Ratio uses Globulin) are always worked out before it.
  const values = useMemo(() => {
    const text: Record<string, string> = {};
    const numbers: Record<string, number> = {};
    for (const { spec, editable } of rows) {
      let value = typed[spec.key] ?? '';
      if (editable && spec.calc && isAuto(spec)) {
        const inputs = spec.calc.inputs.map((key) => numbers[key]);
        const result = inputs.every((input) => input !== undefined)
          ? spec.calc.compute(Object.fromEntries(spec.calc.inputs.map((key, index) => [key, inputs[index]])))
          : null;
        value = result === null || !Number.isFinite(result) ? '' : formatResult(result, spec.decimals);
      }
      text[spec.key] = value;
      const numeric = parseResult(value);
      if (numeric !== null) numbers[spec.key] = numeric;
    }
    return text;
    // isAuto only reads keysInForm, which rows already covers.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [rows, typed]);

  const editableRows = rows.filter((row) => row.editable);
  const notANumber = editableRows.filter((row) => !isAuto(row.spec) && values[row.spec.key].trim() !== '' && parseResult(values[row.spec.key]) === null);
  const negativeCalc = editableRows.filter((row) => isAuto(row.spec) && (parseResult(values[row.spec.key]) ?? 0) < 0);

  function buildRequest(): SaveOrderResultsRequest {
    const items: SaveOrderResultsRequest['items'] = [];
    for (const { item } of entries) {
      const parameters = rows
        .filter((row) => row.item.id === item.id && row.editable && values[row.spec.key].trim() !== '')
        .map((row) => {
          const range = row.spec.range(patient);
          const value = values[row.spec.key].trim();
          return {
            parameterName: row.spec.label,
            resultValue: value,
            unit: row.spec.unit,
            referenceRange: range.text,
            flag: flagFor(value, range),
            remarks: null,
          };
        });
      if (parameters.length > 0) items.push({ itemId: item.id, sampleType: template.sampleType, parameters });
    }
    return { items };
  }

  const request = buildRequest();
  const busy = isSaving || isSubmitting;
  const canSave = editableRows.length > 0 && request.items.length > 0 && notANumber.length === 0 && !busy;
  const allRanges = patient.ageYears !== null && patient.gender !== null;

  return (
    <div className="flex flex-col gap-3 rounded-lg border border-border bg-card p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <FlaskConical className="h-4 w-4 text-primary" />
          <h3 className="text-sm font-semibold tracking-wide text-foreground">{template.title}</h3>
          <Badge variant="secondary">Sample: {template.sampleType}</Badge>
        </div>
        <p className="text-xs text-muted-foreground">
          {allRanges
            ? `Ranges for ${patient.gender}, ${patient.ageYears} yrs`
            : 'Patient age / sex not available: ranges that depend on them show as text, with no H / L.'}
        </p>
      </div>

      <div className="overflow-x-auto rounded-md border border-border">
        <table className="w-full text-sm">
          <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
            <tr>
              <th className="px-3 py-2">Test</th>
              <th className="w-36 px-3 py-2">Result</th>
              <th className="px-3 py-2">Unit</th>
              <th className="px-3 py-2">Reference Range</th>
              <th className="w-14 px-3 py-2 text-center">Flag</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {entries.map(({ item, member }) => (
              <Fragment key={item.id}>
                <tr className="bg-muted/40">
                  <td colSpan={5} className="px-3 py-1.5">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-medium text-muted-foreground">Billed: {item.testName}</span>
                      <LabStatusBadge status={item.status} />
                    </div>
                  </td>
                </tr>
                {member.rows.map((spec) => {
                  const row = rows.find((candidate) => candidate.spec.key === spec.key)!;
                  const value = values[spec.key] ?? '';
                  const range = spec.range(patient);
                  const flag = flagFor(value, range);
                  const auto = isAuto(spec);
                  const invalid = notANumber.includes(row);
                  return (
                    <tr key={spec.key}>
                      <td className="px-3 py-1.5 pl-6 font-medium text-foreground">
                        {spec.label}
                        {auto && (
                          <span className="ml-2 inline-flex items-center gap-1 text-[11px] font-normal text-muted-foreground">
                            <Calculator className="h-3 w-3" />
                            {spec.calc!.formula}
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-1.5">
                        {row.editable && !auto ? (
                          <Input
                            aria-label={spec.label}
                            inputMode="decimal"
                            value={value}
                            onChange={(event) => setTyped((prev) => ({ ...prev, [spec.key]: event.target.value }))}
                            className={cn('h-8 text-sm', invalid && 'border-destructive', (flag === 'High' || flag === 'Low') && 'font-semibold')}
                          />
                        ) : (
                          <span className={cn('text-foreground', (flag === 'High' || flag === 'Low') && 'font-semibold')}>{value || '—'}</span>
                        )}
                      </td>
                      <td className="px-3 py-1.5 text-muted-foreground">{spec.unit ?? ''}</td>
                      <td className="px-3 py-1.5 text-muted-foreground">{range.text}</td>
                      <td className="px-3 py-1.5 text-center">
                        {flagLetter(flag) && (
                          <Badge variant="warning" className="px-1.5">
                            {flagLetter(flag)}
                          </Badge>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>

      {notANumber.length > 0 && (
        <p role="alert" className="text-xs text-destructive">
          Enter a number for: {notANumber.map((row) => row.spec.label).join(', ')}.
        </p>
      )}
      {negativeCalc.length > 0 && (
        <p className="text-xs text-warning">
          {negativeCalc.map((row) => row.spec.label).join(', ')} works out below zero: please check the values it is calculated from.
        </p>
      )}

      {editableRows.length > 0 ? (
        <div className="flex flex-wrap items-center justify-end gap-2">
          <Button type="button" variant="outline" size="sm" disabled={!canSave} onClick={() => onSave(request)}>
            {isSaving && !isSubmitting ? 'Saving…' : 'Save Results'}
          </Button>
          <Button type="button" size="sm" disabled={!canSave} onClick={() => onSaveAndSubmit(request)}>
            {isSubmitting ? 'Submitting…' : 'Save & Submit for Verification'}
          </Button>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">
          {canEnter ? 'These results are past entry (awaiting verification or verified).' : 'You can view these results but not enter them.'}
        </p>
      )}
    </div>
  );
}
