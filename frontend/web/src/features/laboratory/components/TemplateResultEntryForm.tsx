import { Calculator, FlaskConical } from 'lucide-react';
import { Fragment, useMemo, useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { cn } from '@/lib/utils';
import {
  flagFor,
  formatResult,
  lineRange,
  NO_SAVED_RANGES,
  parseResult,
  RANGES_BY_SEX_AND_AGE,
  resolveRange,
  tidyResult,
  type PatientRangeContext,
  type ReferenceRangeLookup,
  type ResultRowSpec,
  type TemplateMatch,
} from '../resultTemplates';
import type { LabOrderItem, LabResultFlag, SaveOrderResultsRequest } from '../types';

interface FormRow {
  spec: ResultRowSpec;
  item: LabOrderItem;
  editable: boolean;
}

interface TemplateResultEntryFormProps {
  match: TemplateMatch;
  patient: PatientRangeContext;
  /** Results can be entered, and edited again, whatever the tests' status (ADR-207): the save
   * runs whatever steps a test hasn't been through. */
  canEnter: boolean;
  isSaving: boolean;
  onSave: (request: SaveOrderResultsRequest) => void;
  /** Ranges saved on Reference Ranges (ADR-208); a line without one keeps its built-in range. */
  ranges?: ReferenceRangeLookup;
}

/** The select option that turns a pick-list line into a typed one. */
const TYPE_OTHER = '__type_other__';
/** Totals within this of the target pass (a counter's 99.9 for 100). */
const SUM_TOLERANCE = 0.5;

const SELECT_CLASS =
  'h-8 w-full rounded-md border border-input bg-background px-2 text-sm text-foreground shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background';

function savedValue(item: LabOrderItem, label: string): string {
  return item.parameters.find((parameter) => parameter.parameterName === label)?.resultValue ?? '';
}

/** What a line starts with: its saved result, or for a test with nothing saved yet its usual
 * value ("Nil", "Negative", "Result awaited"). */
function startingValue({ spec, item }: FormRow): string {
  return item.parameters.length > 0 ? savedValue(item, spec.label) : (spec.defaultValue ?? '');
}

const kindOf = (spec: ResultRowSpec) => spec.kind ?? 'number';

function flagLetter(flag: LabResultFlag | null): string {
  if (flag === 'High') return 'H';
  if (flag === 'Low') return 'L';
  return '';
}

/**
 * One form for a whole report section (e.g. Haematology, or the ANC Profile billed as one test):
 * the technician types or picks the results in one place, with each line's unit and reference
 * range already filled in, usual values ("Nil", "Negative") pre-filled for tests not yet entered,
 * calculated lines worked out as they type, and H / L marked against the range. Lines are saved
 * against the billed item they belong to — the order and its items are the same ones the
 * per-test form uses.
 */
export function TemplateResultEntryForm({ match, patient, canEnter, isSaving, onSave, ranges = NO_SAVED_RANGES }: TemplateResultEntryFormProps) {
  const { template, entries } = match;
  const rangeOf = (spec: ResultRowSpec) => {
    const { unit, range } = lineRange(spec, ranges);
    return { unit, range: resolveRange(range, patient) };
  };

  const rows: FormRow[] = useMemo(
    () =>
      entries.flatMap(({ item, member }) =>
        member.rows.map((spec) => ({ spec, item, editable: canEnter })),
      ),
    [entries, canEnter],
  );
  const keysInForm = useMemo(() => new Set(rows.map((row) => row.spec.key)), [rows]);
  const isAuto = (spec: ResultRowSpec) => Boolean(spec.calc && spec.calc.inputs.every((key) => keysInForm.has(key)));

  const [typed, setTyped] = useState<Record<string, string>>(() => Object.fromEntries(rows.map((row) => [row.spec.key, startingValue(row)])));
  // Pick-list lines the technician switched to typing (or whose saved result isn't on the list).
  const [typingInstead, setTypingInstead] = useState<Set<string>>(
    () =>
      new Set(
        rows
          .filter((row) => kindOf(row.spec) === 'choice' && startingValue(row) !== '' && !row.spec.choices?.includes(startingValue(row)))
          .map((row) => row.spec.key),
      ),
  );
  const setValue = (key: string, value: string) => setTyped((prev) => ({ ...prev, [key]: value }));

  // A calculated line is worked out once every input has a number, and can be typed otherwise
  // (or when it can't be worked out, as LDL with triglycerides over 400). Two passes cover a
  // calculation that uses another listed after it.
  const { values, calculated } = useMemo(() => {
    const text: Record<string, string> = {};
    const numbers: Record<string, number> = {};
    const worked = new Set<string>();
    for (const { spec } of rows) {
      text[spec.key] = typed[spec.key] ?? '';
      const numeric = parseResult(text[spec.key]);
      if (numeric !== null) numbers[spec.key] = numeric;
    }
    for (let pass = 0; pass < 2; pass += 1) {
      for (const { spec, editable } of rows) {
        if (!editable || !spec.calc || !isAuto(spec)) continue;
        const inputs = spec.calc.inputs.map((key) => numbers[key]);
        if (inputs.some((input) => input === undefined)) continue;
        const result = spec.calc.compute(Object.fromEntries(spec.calc.inputs.map((key, index) => [key, inputs[index]])));
        if (result === null || !Number.isFinite(result)) continue;
        text[spec.key] = formatResult(result, spec.decimals);
        numbers[spec.key] = parseResult(text[spec.key])!;
        worked.add(spec.key);
      }
    }
    return { values: text, calculated: worked };
    // isAuto only reads keysInForm, which rows already covers.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [rows, typed]);

  const editableRows = rows.filter((row) => row.editable);
  const notANumber = editableRows.filter(
    (row) => kindOf(row.spec) === 'number' && !calculated.has(row.spec.key) && values[row.spec.key].trim() !== '' && parseResult(values[row.spec.key]) === null,
  );
  const negativeCalc = editableRows.filter((row) => calculated.has(row.spec.key) && (parseResult(values[row.spec.key]) ?? 0) < 0);
  const sumWarnings = (template.sumChecks ?? []).flatMap((check) => {
    if (!check.keys.every((key) => keysInForm.has(key))) return [];
    const filled = check.keys.map((key) => parseResult(values[key] ?? '')).filter((value): value is number => value !== null);
    if (filled.length === 0) return [];
    const total = filled.reduce((sum, value) => sum + value, 0);
    return Math.abs(total - check.total) > SUM_TOLERANCE ? [`${check.label} adds up to ${formatResult(total, 1)}, not ${check.total}.`] : [];
  });

  const flagOf = (spec: ResultRowSpec, value: string, range: ReturnType<typeof rangeOf>['range']) =>
    kindOf(spec) === 'number' ? flagFor(value, range) : null;

  function buildRequest(): SaveOrderResultsRequest {
    const items: SaveOrderResultsRequest['items'] = [];
    for (const { item } of entries) {
      const parameters = rows
        .filter((row) => row.item.id === item.id && row.editable && values[row.spec.key].trim() !== '')
        .map((row) => {
          const { unit, range } = rangeOf(row.spec);
          // "113 . 0" is saved as "113.0" (tidyResult).
          const value = tidyResult(values[row.spec.key]);
          return {
            parameterName: row.spec.label,
            resultValue: value,
            unit,
            referenceRange: range.text,
            flag: flagOf(row.spec, value, range),
            remarks: null,
          };
        });
      if (parameters.length > 0) items.push({ itemId: item.id, sampleType: template.sampleType, parameters });
    }
    return { items };
  }

  const request = buildRequest();
  const canSave = editableRows.length > 0 && request.items.length > 0 && !isSaving;
  const prefilled = canEnter && rows.some((row) => row.item.parameters.length === 0 && row.spec.defaultValue);
  const allRanges = patient.ageYears !== null && patient.gender !== null;

  function renderInput(row: FormRow, value: string, highlighted: boolean) {
    const { spec } = row;
    if (kindOf(spec) === 'choice' && !typingInstead.has(spec.key)) {
      return (
        <select
          aria-label={spec.label}
          value={value}
          onChange={(event) => {
            if (event.target.value === TYPE_OTHER) {
              setTypingInstead((prev) => new Set(prev).add(spec.key));
              setValue(spec.key, '');
            } else {
              setValue(spec.key, event.target.value);
            }
          }}
          className={SELECT_CLASS}
        >
          <option value="">—</option>
          {(spec.choices ?? []).map((choice) => (
            <option key={choice} value={choice}>
              {choice}
            </option>
          ))}
          <option value={TYPE_OTHER}>Type something else…</option>
        </select>
      );
    }
    const input = (
      <Input
        aria-label={spec.label}
        inputMode={kindOf(spec) === 'number' ? 'decimal' : 'text'}
        placeholder={spec.placeholder}
        value={value}
        onChange={(event) => setValue(spec.key, event.target.value)}
        className={cn('h-8 text-sm', notANumber.includes(row) && 'border-warning', highlighted && 'font-semibold')}
      />
    );
    if (kindOf(spec) !== 'choice') return input;
    return (
      <div className="flex items-center gap-1">
        {input}
        <Button
          type="button"
          variant="ghost"
          size="sm"
          className="h-8 px-2 text-xs"
          onClick={() => {
            setTypingInstead((prev) => {
              const next = new Set(prev);
              next.delete(spec.key);
              return next;
            });
            setValue(spec.key, spec.choices?.includes(value) ? value : '');
          }}
        >
          List
        </Button>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-3 rounded-lg border border-border bg-card p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <FlaskConical className="h-4 w-4 text-primary" />
          <h3 className="text-sm font-semibold tracking-wide text-foreground">{template.title}</h3>
          <Badge variant="secondary">Sample: {template.sampleType}</Badge>
        </div>
        {RANGES_BY_SEX_AND_AGE ? (
          <p className="text-xs text-muted-foreground">
            {allRanges
              ? `Ranges for ${patient.gender}, ${patient.ageYears} yrs`
              : 'Patient age / sex not available: ranges that depend on them show as text, with no H / L.'}
          </p>
        ) : (
          prefilled && <p className="text-xs text-muted-foreground">Usual values (Nil, Negative…) are filled in: change any that differ.</p>
        )}
      </div>

      <div className="overflow-x-auto rounded-md border border-border">
        <table className="w-full text-sm">
          <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
            <tr>
              <th className="px-3 py-2">Test</th>
              <th className="w-56 px-3 py-2">Result</th>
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
                      <Badge variant={item.parameters.length > 0 ? 'success' : 'secondary'}>
                        {item.parameters.length > 0 ? 'Entered' : 'Not entered'}
                      </Badge>
                    </div>
                  </td>
                </tr>
                {member.rows.map((spec) => {
                  const row = rows.find((candidate) => candidate.item.id === item.id && candidate.spec.key === spec.key)!;
                  const value = values[spec.key] ?? '';
                  const { unit, range } = rangeOf(spec);
                  const flag = flagOf(spec, value, range);
                  const highlighted = flag === 'High' || flag === 'Low';
                  const worked = calculated.has(spec.key);
                  return (
                    <tr key={spec.key}>
                      <td className="px-3 py-1.5 pl-6 font-medium text-foreground">
                        {spec.label}
                        {isAuto(spec) && (
                          <span className="ml-2 inline-flex items-center gap-1 text-[11px] font-normal text-muted-foreground">
                            <Calculator className="h-3 w-3" />
                            {spec.calc!.formula}
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-1.5">
                        {row.editable && !worked ? (
                          renderInput(row, value, highlighted)
                        ) : (
                          <span className={cn('text-foreground', highlighted && 'font-semibold')}>{value || '—'}</span>
                        )}
                      </td>
                      <td className="px-3 py-1.5 text-muted-foreground">{unit ?? ''}</td>
                      <td className="whitespace-pre-line px-3 py-1.5 text-muted-foreground">{range.text}</td>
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
        <p className="text-xs text-warning">
          Not a number, so no H / L: {notANumber.map((row) => row.spec.label).join(', ')}. It is saved and printed as typed.
        </p>
      )}
      {negativeCalc.length > 0 && (
        <p className="text-xs text-warning">
          {negativeCalc.map((row) => row.spec.label).join(', ')} works out below zero: please check the values it is calculated from.
        </p>
      )}
      {sumWarnings.map((warning) => (
        <p key={warning} className="text-xs text-warning">
          {warning}
        </p>
      ))}

      {canEnter ? (
        <div className="flex flex-wrap items-center justify-end gap-2">
          <Button type="button" size="sm" disabled={!canSave} onClick={() => onSave(request)}>
            {isSaving ? 'Saving…' : 'Save Results'}
          </Button>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">You can view these results but not enter them.</p>
      )}
    </div>
  );
}
