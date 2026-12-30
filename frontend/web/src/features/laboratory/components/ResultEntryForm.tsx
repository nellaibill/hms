import { Plus, X } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { generateClientId } from '@/lib/id';
import { flagFor, parseRangeText, tidyResult } from '../resultTemplates';
import { LAB_RESULT_FLAGS, type LabOrderItem, type LabResultFlag, type ResultParameterRequest } from '../types';

/** Result-entry-only flow: no flag picked, but the range is a plain "low - high", "Up to 5" or
 * "10 and above", so the result is marked H / L / Normal against it. */
function autoFlag(value: string, referenceRange: string | null | undefined): LabResultFlag | null {
  const range = parseRangeText(referenceRange);
  return range ? flagFor(value, range) : null;
}

const EDITABLE_STATUSES: LabOrderItem['status'][] = ['Processing', 'ResultEntryInProgress', 'CorrectionRequired'];

interface DraftRow extends ResultParameterRequest {
  key: string;
}

interface RowDefaults {
  parameterName?: string;
  unit?: string | null;
  referenceRange?: string | null;
}

function toDraftRows(item: LabOrderItem, defaults: RowDefaults): DraftRow[] {
  if (item.parameters.length === 0) {
    return [
      {
        key: generateClientId(),
        parameterName: defaults.parameterName ?? '',
        resultValue: '',
        unit: defaults.unit ?? '',
        referenceRange: defaults.referenceRange ?? '',
        flag: null,
        remarks: '',
      },
    ];
  }
  return item.parameters.map((parameter) => ({
    key: parameter.id,
    parameterName: parameter.parameterName,
    resultValue: parameter.resultValue,
    unit: parameter.unit ?? '',
    referenceRange: parameter.referenceRange ?? '',
    flag: parameter.flag ?? null,
    remarks: parameter.remarks ?? '',
  }));
}

interface ResultEntryFormProps {
  item: LabOrderItem;
  isSavingDraft: boolean;
  isSubmitting: boolean;
  onSaveDraft: (parameters: ResultParameterRequest[]) => void;
  /** Left out in the result-entry-only flow (ADR-207), where a save completes the test. */
  onSubmitForVerification?: (parameters: ResultParameterRequest[]) => void;
  /** Result-entry-only flow: editable whatever the item's status (the save catches it up). */
  alwaysEditable?: boolean;
  saveLabel?: string;
  /** Fills the first empty row's parameter name, e.g. the test's own name. */
  defaultParameterName?: string;
  /** Fill the first empty row's unit and range from the test's saved reference range (ADR-208). */
  defaultUnit?: string | null;
  defaultReferenceRange?: string | null;
}

/**
 * A dynamic list of result-parameter rows for one LabOrderItem. A test with no results yet
 * starts with one row, filled with whatever defaults the page passes (the test's name, and the
 * unit and range saved for it on Reference Ranges); every other row starts empty. Meant to be mounted keyed by item.id (one instance per item in
 * the Tests/Results tab's item list) so its local draft state naturally resets when the viewer
 * switches items, with no extra effect needed.
 */
export function ResultEntryForm({
  item,
  isSavingDraft,
  isSubmitting,
  onSaveDraft,
  onSubmitForVerification,
  alwaysEditable,
  saveLabel = 'Save Draft',
  defaultParameterName,
  defaultUnit,
  defaultReferenceRange,
}: ResultEntryFormProps) {
  const [rows, setRows] = useState<DraftRow[]>(() =>
    toDraftRows(item, { parameterName: defaultParameterName, unit: defaultUnit, referenceRange: defaultReferenceRange }),
  );
  const isEditable = alwaysEditable ?? EDITABLE_STATUSES.includes(item.status);

  function updateRow(key: string, patch: Partial<DraftRow>) {
    setRows((prev) => prev.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  }

  function addRow() {
    setRows((prev) => [...prev, { key: generateClientId(), parameterName: '', resultValue: '', unit: '', referenceRange: '', flag: null, remarks: '' }]);
  }

  function removeRow(key: string) {
    setRows((prev) => (prev.length > 1 ? prev.filter((row) => row.key !== key) : prev));
  }

  function toRequest(): ResultParameterRequest[] {
    return rows
      // A row the result-entry-only flow pre-fills with the test's name counts only once a result is typed.
      .filter((row) =>
        alwaysEditable ? row.resultValue.trim().length > 0 : row.parameterName.trim().length > 0 || row.resultValue.trim().length > 0,
      )
      .map((row) => ({
        parameterName: row.parameterName.trim() || (alwaysEditable ? (defaultParameterName ?? '') : ''),
        // "113 . 0" is saved as "113.0" (tidyResult), so it reads as a number and gets its flag.
        resultValue: tidyResult(row.resultValue),
        unit: row.unit?.trim() || null,
        referenceRange: row.referenceRange?.trim() || null,
        flag: row.flag ?? (alwaysEditable ? autoFlag(row.resultValue, row.referenceRange) : null),
        remarks: row.remarks?.trim() || null,
      }));
  }

  if (!isEditable) {
    return (
      <div className="flex flex-col gap-2">
        {item.parameters.length === 0 ? (
          <p className="text-sm text-muted-foreground">No result parameters recorded.</p>
        ) : (
          <div className="overflow-x-auto rounded-md border border-border">
            <table className="w-full text-sm">
              <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
                <tr>
                  <th className="px-3 py-2">Parameter</th>
                  <th className="px-3 py-2">Result</th>
                  <th className="px-3 py-2">Unit</th>
                  <th className="px-3 py-2">Reference Range</th>
                  <th className="px-3 py-2">Flag</th>
                  <th className="px-3 py-2">Remarks</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {item.parameters.map((parameter) => (
                  <tr key={parameter.id}>
                    <td className="px-3 py-2 font-medium text-foreground">{parameter.parameterName}</td>
                    <td className="px-3 py-2 text-foreground">{parameter.resultValue}</td>
                    <td className="px-3 py-2 text-muted-foreground">{parameter.unit ?? '—'}</td>
                    <td className="whitespace-pre-line px-3 py-2 text-muted-foreground">{parameter.referenceRange ?? '—'}</td>
                    <td className="px-3 py-2">
                      {parameter.flag ? (
                        <Badge variant={parameter.flag === 'Normal' ? 'secondary' : parameter.flag === 'Critical' ? 'destructive' : 'warning'}>
                          {parameter.flag}
                        </Badge>
                      ) : (
                        <span className="text-muted-foreground">—</span>
                      )}
                    </td>
                    <td className="px-3 py-2 text-muted-foreground">{parameter.remarks ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-col gap-2">
        {rows.map((row) => (
          <div key={row.key} className="grid grid-cols-1 gap-2 rounded-md border border-dashed border-border p-2.5 sm:grid-cols-6 sm:items-end xl:grid-cols-12">
            <div className="flex flex-col gap-1 sm:col-span-3 xl:col-span-3">
              <Label htmlFor={`param-name-${row.key}`} className="text-[11px]">
                Parameter
              </Label>
              <Input
                id={`param-name-${row.key}`}
                value={row.parameterName}
                onChange={(event) => updateRow(row.key, { parameterName: event.target.value })}
                className="h-8 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1 sm:col-span-3 xl:col-span-2">
              <Label htmlFor={`param-value-${row.key}`} className="text-[11px]">
                Result
              </Label>
              <Input
                id={`param-value-${row.key}`}
                value={row.resultValue}
                onChange={(event) => updateRow(row.key, { resultValue: event.target.value })}
                className="h-8 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1 sm:col-span-2 xl:col-span-1">
              <Label htmlFor={`param-unit-${row.key}`} className="text-[11px]">
                Unit
              </Label>
              <Input
                id={`param-unit-${row.key}`}
                value={row.unit ?? ''}
                onChange={(event) => updateRow(row.key, { unit: event.target.value })}
                className="h-8 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1 sm:col-span-2 xl:col-span-2">
              <Label htmlFor={`param-range-${row.key}`} className="text-[11px]">
                Reference Range
              </Label>
              {/* ADR-256: several lines, so a range typed on Reference Ranges one per line keeps
                  its line breaks here and on the report. */}
              <textarea
                id={`param-range-${row.key}`}
                value={row.referenceRange ?? ''}
                rows={Math.max(1, (row.referenceRange ?? '').split('\n').length)}
                onChange={(event) => updateRow(row.key, { referenceRange: event.target.value })}
                className="flex w-full resize-none rounded-md border border-input bg-background px-3 text-foreground shadow-sm transition-colors [field-sizing:content] placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background disabled:cursor-not-allowed disabled:opacity-50 min-h-8 py-1.5 text-xs"
              />
            </div>
            <div className="flex flex-col gap-1 sm:col-span-2 xl:col-span-2">
              <Label htmlFor={`param-flag-${row.key}`} className="text-[11px]">
                Flag
              </Label>
              <Select
                value={row.flag ?? 'none'}
                onValueChange={(value) => updateRow(row.key, { flag: value === 'none' ? null : (value as LabResultFlag) })}
              >
                <SelectTrigger id={`param-flag-${row.key}`} className="h-8 text-xs">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="none">—</SelectItem>
                  {LAB_RESULT_FLAGS.map((flag) => (
                    <SelectItem key={flag} value={flag}>
                      {flag}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="flex flex-col gap-1 sm:col-span-5 xl:col-span-1">
              <Label htmlFor={`param-remarks-${row.key}`} className="text-[11px]">
                Remarks
              </Label>
              <Input
                id={`param-remarks-${row.key}`}
                value={row.remarks ?? ''}
                onChange={(event) => updateRow(row.key, { remarks: event.target.value })}
                className="h-8 text-xs"
              />
            </div>
            <div className="flex sm:col-span-1 xl:col-span-1 sm:justify-end">
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className="h-8 w-8"
                aria-label="Remove parameter"
                disabled={rows.length <= 1}
                onClick={() => removeRow(row.key)}
              >
                <X className="h-3.5 w-3.5" />
              </Button>
            </div>
          </div>
        ))}
      </div>

      <div className="flex items-center justify-between">
        <Button type="button" variant="outline" size="sm" className="gap-1.5" onClick={addRow}>
          <Plus className="h-3.5 w-3.5" />
          Add Parameter
        </Button>
        <div className="flex gap-2">
          <Button
            type="button"
            variant={onSubmitForVerification ? 'outline' : 'default'}
            size="sm"
            disabled={isSavingDraft || isSubmitting || (!onSubmitForVerification && toRequest().length === 0)}
            onClick={() => onSaveDraft(toRequest())}
          >
            {isSavingDraft ? 'Saving…' : saveLabel}
          </Button>
          {onSubmitForVerification && (
            <Button
              type="button"
              size="sm"
              disabled={isSavingDraft || isSubmitting || toRequest().length === 0}
              onClick={() => onSubmitForVerification(toRequest())}
            >
              {isSubmitting ? 'Submitting…' : 'Submit for Verification'}
            </Button>
          )}
        </div>
      </div>
    </div>
  );
}
