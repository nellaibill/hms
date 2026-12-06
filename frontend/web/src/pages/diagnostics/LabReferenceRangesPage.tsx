import { Loader2, RotateCcw, Ruler, Search, Users } from 'lucide-react';
import { memo, useCallback, useEffect, useMemo, useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useAuth } from '@/features/auth/AuthContext';
import { useAllDiagnosticServicesQuery, useDiagnosticCategoriesQuery } from '@/features/diagnostics';
import {
  CHILD_AGE_YEARS,
  RESULT_TEMPLATES,
  normaliseTestName,
  parseResult,
  resolveRange,
  sameRange,
  serviceRangeKey,
  templateRowRangeKey,
  useLabReferenceRangesQuery,
  useSaveLabReferenceRangesMutation,
  type LabReferenceRangeEntry,
} from '@/features/laboratory';
import { cn } from '@/lib/utils';

/**
 * Laboratory Workflow → Reference Ranges (ADR-208): where the lab sets the normal ranges and units
 * the result forms fill in. "Profiles" holds the lines of the built-in result templates (the Liver
 * Function Test), which start from their built-in ranges; "Single tests" holds every other active
 * lab test, which has no range until one is set here. A change applies to results entered from
 * now on — results already saved keep the range they were saved with.
 */

/** One line as the page edits it: every box as typed. */
interface RangeDraft {
  unit: string;
  allLow: string;
  allHigh: string;
  maleLow: string;
  maleHigh: string;
  femaleLow: string;
  femaleHigh: string;
  childLow: string;
  childHigh: string;
  text: string;
}

const EMPTY_DRAFT: RangeDraft = {
  unit: '',
  allLow: '',
  allHigh: '',
  maleLow: '',
  maleHigh: '',
  femaleLow: '',
  femaleHigh: '',
  childLow: '',
  childHigh: '',
  text: '',
};

type BoundsPrefix = 'all' | 'male' | 'female' | 'child';

function toDraft(entry: Omit<LabReferenceRangeEntry, 'key'> | null | undefined, unit?: string | null): RangeDraft {
  return {
    unit: (entry?.unit ?? unit ?? '').trim(),
    allLow: entry?.all?.low ?? '',
    allHigh: entry?.all?.high ?? '',
    maleLow: entry?.male?.low ?? '',
    maleHigh: entry?.male?.high ?? '',
    femaleLow: entry?.female?.low ?? '',
    femaleHigh: entry?.female?.high ?? '',
    childLow: entry?.child?.low ?? '',
    childHigh: entry?.child?.high ?? '',
    text: entry?.text ?? '',
  };
}

function toEntry(key: string, draft: RangeDraft): LabReferenceRangeEntry {
  const bounds = (prefix: BoundsPrefix) => {
    const low = draft[`${prefix}Low`].trim();
    const high = draft[`${prefix}High`].trim();
    return low || high ? { low: low || null, high: high || null } : null;
  };
  return {
    key,
    unit: draft.unit.trim() || null,
    all: bounds('all'),
    male: bounds('male'),
    female: bounds('female'),
    child: bounds('child'),
    text: draft.text.trim() || null,
  };
}

const isBlank = (draft: RangeDraft) => Object.values(draft).every((value) => value.trim() === '');
const hasSpecialRanges = (draft: RangeDraft) =>
  [draft.maleLow, draft.maleHigh, draft.femaleLow, draft.femaleHigh, draft.childLow, draft.childHigh].some((value) => value.trim() !== '');

const BOUND_LABELS: Record<BoundsPrefix, string> = {
  all: 'Normal range',
  male: 'Male',
  female: 'Female',
  child: `Child (${CHILD_AGE_YEARS.min}–${CHILD_AGE_YEARS.max} yrs)`,
};

/** What is wrong with a line's numbers, in words — empty when it can be saved. */
function draftErrors(draft: RangeDraft): string[] {
  const errors: string[] = [];
  for (const prefix of ['all', 'male', 'female', 'child'] as const) {
    const low = draft[`${prefix}Low`].trim();
    const high = draft[`${prefix}High`].trim();
    const lowNumber = low ? parseResult(low) : null;
    const highNumber = high ? parseResult(high) : null;
    if ((low && lowNumber === null) || (high && highNumber === null)) errors.push(`${BOUND_LABELS[prefix]}: enter numbers only.`);
    else if (lowNumber !== null && highNumber !== null && lowNumber > highNumber) errors.push(`${BOUND_LABELS[prefix]}: low is higher than high.`);
  }
  if (draft.unit.trim().length > 30) errors.push('Unit: 30 characters at most.');
  if (draft.text.trim().length > 200) errors.push('Text: 200 characters at most.');
  return errors;
}

/** How the line prints when the patient's sex is not known — e.g. "Up to 5". */
function printsAs(draft: RangeDraft): string {
  return resolveRange(toEntry('', draft), { ageYears: null, gender: null }).text;
}

interface LineSpec {
  key: string;
  label: string;
  detail?: string;
  /** Profile lines only: the template's built-in unit and range. */
  builtIn?: RangeDraft;
}

interface RangeLineProps {
  line: LineSpec;
  draft: RangeDraft;
  /** Profile line: differs from its built-in range. */
  changed: boolean;
  /** Typed in since the last save. */
  unsaved: boolean;
  expanded: boolean;
  readOnly: boolean;
  onChange: (key: string, patch: Partial<RangeDraft>) => void;
  onToggle: (key: string) => void;
  onReset: (key: string) => void;
}

function BoundsInputs({
  prefix,
  draft,
  label,
  readOnly,
  onChange,
}: {
  prefix: BoundsPrefix;
  draft: RangeDraft;
  label: string;
  readOnly: boolean;
  onChange: (patch: Partial<RangeDraft>) => void;
}) {
  return (
    <div className="flex items-center gap-1">
      <Input
        aria-label={`${label} low`}
        inputMode="decimal"
        placeholder="Low"
        value={draft[`${prefix}Low`]}
        disabled={readOnly}
        onChange={(event) => onChange({ [`${prefix}Low`]: event.target.value })}
        className="h-8 w-16 text-sm"
      />
      <span className="text-muted-foreground">–</span>
      <Input
        aria-label={`${label} high`}
        inputMode="decimal"
        placeholder="High"
        value={draft[`${prefix}High`]}
        disabled={readOnly}
        onChange={(event) => onChange({ [`${prefix}High`]: event.target.value })}
        className="h-8 w-16 text-sm"
      />
    </div>
  );
}

// Memoised: only the line being typed in re-renders, which keeps a list of ~250 tests quick.
const RangeLine = memo(function RangeLine({ line, draft, changed, unsaved, expanded, readOnly, onChange, onToggle, onReset }: RangeLineProps) {
  const change = (patch: Partial<RangeDraft>) => onChange(line.key, patch);
  const errors = draftErrors(draft);
  const preview = printsAs(draft);
  const specialCount = (['male', 'female', 'child'] as const).filter((prefix) => draft[`${prefix}Low`].trim() || draft[`${prefix}High`].trim()).length;

  return (
    <>
      <tr className={cn(unsaved && 'bg-primary/5')}>
        <td className="px-3 py-1.5 align-top">
          <div className="font-medium text-foreground">{line.label}</div>
          {line.detail && <div className="text-[11px] text-muted-foreground">{line.detail}</div>}
          {preview && <div className="text-[11px] text-muted-foreground">Prints: {preview}</div>}
        </td>
        <td className="px-3 py-1.5 align-top">
          <Input
            aria-label={`${line.label} unit`}
            value={draft.unit}
            disabled={readOnly}
            onChange={(event) => change({ unit: event.target.value })}
            className="h-8 w-20 text-sm"
          />
        </td>
        <td className="px-3 py-1.5 align-top">
          <BoundsInputs prefix="all" draft={draft} label={`${line.label} normal range`} readOnly={readOnly} onChange={change} />
        </td>
        <td className="px-3 py-1.5 align-top">
          <Input
            aria-label={`${line.label} text`}
            placeholder="e.g. Negative"
            value={draft.text}
            disabled={readOnly}
            onChange={(event) => change({ text: event.target.value })}
            className="h-8 w-32 text-sm"
          />
        </td>
        <td className="px-3 py-1.5 align-top">
          <Button type="button" variant={expanded ? 'secondary' : 'outline'} size="sm" className="h-8 gap-1.5" onClick={() => onToggle(line.key)}>
            <Users className="h-3.5 w-3.5" />
            Sex / age{specialCount > 0 ? ` (${specialCount})` : ''}
          </Button>
        </td>
        <td className="px-3 py-1.5 align-top">
          <div className="flex items-center gap-2">
            {line.builtIn ? (
              <Badge variant={changed ? 'warning' : 'secondary'} className="whitespace-nowrap">
                {changed ? 'Changed' : 'Built-in'}
              </Badge>
            ) : (
              <Badge variant={isBlank(draft) ? 'secondary' : 'success'} className="whitespace-nowrap">
                {isBlank(draft) ? 'Not set' : 'Set'}
              </Badge>
            )}
            {!readOnly && (line.builtIn ? changed : !isBlank(draft)) && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="h-7 gap-1 px-2 text-xs"
                onClick={() => onReset(line.key)}
                title={line.builtIn ? 'Go back to the built-in range' : 'Clear this range'}
              >
                <RotateCcw className="h-3 w-3" />
                {line.builtIn ? 'Built-in' : 'Clear'}
              </Button>
            )}
          </div>
        </td>
      </tr>
      {expanded && (
        <tr className={cn(unsaved && 'bg-primary/5')}>
          <td />
          <td colSpan={5} className="px-3 pb-2">
            <div className="flex flex-wrap items-center gap-x-5 gap-y-2 rounded-md border border-dashed border-border px-3 py-2">
              {(['male', 'female', 'child'] as const).map((prefix) => (
                <div key={prefix} className="flex items-center gap-2">
                  <span className="text-xs font-medium text-muted-foreground">{BOUND_LABELS[prefix]}</span>
                  <BoundsInputs prefix={prefix} draft={draft} label={`${line.label} ${BOUND_LABELS[prefix]}`} readOnly={readOnly} onChange={change} />
                </div>
              ))}
              <p className="w-full text-[11px] text-muted-foreground">
                Used instead of the normal range for that patient. With a child range set, a patient under {CHILD_AGE_YEARS.min} year or of unknown age
                gets the ranges printed as text, with no H / L.
              </p>
            </div>
          </td>
        </tr>
      )}
      {errors.length > 0 && (
        <tr>
          <td />
          <td colSpan={5} className="px-3 pb-2 text-xs text-destructive" role="alert">
            {errors.join(' ')}
          </td>
        </tr>
      )}
    </>
  );
});

function RangeTable({
  lines,
  drafts,
  baseline,
  expanded,
  readOnly,
  onChange,
  onToggle,
  onReset,
}: {
  lines: LineSpec[];
  drafts: Record<string, RangeDraft>;
  baseline: Record<string, RangeDraft>;
  expanded: Set<string>;
  readOnly: boolean;
  onChange: RangeLineProps['onChange'];
  onToggle: RangeLineProps['onToggle'];
  onReset: RangeLineProps['onReset'];
}) {
  return (
    <div className="overflow-x-auto rounded-md border border-border">
      <table className="w-full text-sm">
        <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
          <tr>
            <th className="px-3 py-2">Test</th>
            <th className="px-3 py-2">Unit</th>
            <th className="whitespace-nowrap px-3 py-2">Normal Range</th>
            <th className="px-3 py-2">Or Text</th>
            <th className="px-3 py-2">By Sex / Age</th>
            <th className="px-3 py-2" />
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {lines.map((line) => {
            const base = baseline[line.key] ?? EMPTY_DRAFT;
            const draft = drafts[line.key] ?? base;
            return (
              <RangeLine
                key={line.key}
                line={line}
                draft={draft}
                changed={line.builtIn ? !sameRange(toEntry('', draft), toEntry('', line.builtIn)) : false}
                unsaved={draft !== base && !sameRange(toEntry('', draft), toEntry('', base))}
                expanded={expanded.has(line.key)}
                readOnly={readOnly}
                onChange={onChange}
                onToggle={onToggle}
                onReset={onReset}
              />
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

const ALL_SAMPLES = 'All samples';
const NOT_SET_FILTER = 'Not set yet';

export default function LabReferenceRangesPage() {
  const { hasPermission } = useAuth();
  const readOnly = !hasPermission('diagnostics.edit');

  const rangesQuery = useLabReferenceRangesQuery();
  const labQuery = useAllDiagnosticServicesQuery('Laboratory');
  const categoriesQuery = useDiagnosticCategoriesQuery({ pageSize: 100, sort: 'name' });
  const saveMutation = useSaveLabReferenceRangesMutation();

  // Only the lines typed in since the last save; every other line shows its saved (or built-in)
  // value. Kept apart from the loaded data so a background refetch never wipes what is typed.
  const [edits, setEdits] = useState<Record<string, RangeDraft>>({});
  const [expandedKeys, setExpandedKeys] = useState<Set<string>>(new Set());
  const [search, setSearch] = useState('');
  const [sample, setSample] = useState(ALL_SAMPLES);
  const [activeTab, setActiveTab] = useState('profiles');

  const savedEntries = useMemo(() => rangesQuery.data?.entries ?? [], [rangesQuery.data]);
  const savedByKey = useMemo(() => new Map(savedEntries.map((entry) => [entry.key, entry])), [savedEntries]);

  const profileSections = useMemo(
    () =>
      RESULT_TEMPLATES.map((template) => ({
        template,
        lines: template.members.flatMap((member) =>
          member.rows.map<LineSpec>((row) => ({
            key: templateRowRangeKey(template, row),
            label: row.label,
            detail: row.calc ? `Worked out: ${row.calc.formula}` : undefined,
            builtIn: toDraft(row.defaultRange, row.unit),
          })),
        ),
      })),
    [],
  );

  // Every active lab test but the packages (billed as one item, entered on their own tests) and
  // the tests a profile above already covers.
  const singleTests = useMemo(() => {
    const categoryNames = new Map((categoriesQuery.data?.items ?? []).map((category) => [category.id, category.name]));
    const inProfiles = new Set(RESULT_TEMPLATES.flatMap((template) => template.members.map((member) => normaliseTestName(member.testName))));
    return (labQuery.data ?? [])
      .filter((service) => service.isActive)
      .filter((service) => !/^packages?$/i.test((categoryNames.get(service.categoryId) ?? '').trim()))
      .filter((service) => !inProfiles.has(normaliseTestName(service.name)))
      .sort((a, b) => (a.sortOrder ?? Number.MAX_SAFE_INTEGER) - (b.sortOrder ?? Number.MAX_SAFE_INTEGER) || a.name.localeCompare(b.name))
      .map((service) => ({
        key: serviceRangeKey(service.id),
        label: service.name,
        detail: [service.sampleType, categoryNames.get(service.categoryId)].filter(Boolean).join(' · ') || undefined,
        sampleType: service.sampleType ?? 'No sample set',
      }));
  }, [labQuery.data, categoriesQuery.data]);

  // What each line holds before any typing: the saved entry, else the built-in range (profiles)
  // or nothing (single tests).
  const baseline = useMemo(() => {
    const result: Record<string, RangeDraft> = {};
    for (const section of profileSections) {
      for (const line of section.lines) result[line.key] = savedByKey.has(line.key) ? toDraft(savedByKey.get(line.key), line.builtIn?.unit) : line.builtIn!;
    }
    for (const test of singleTests) result[test.key] = toDraft(savedByKey.get(test.key));
    return result;
  }, [profileSections, singleTests, savedByKey]);

  const builtInByKey = useMemo(() => {
    const map = new Map<string, RangeDraft>();
    for (const section of profileSections) for (const line of section.lines) map.set(line.key, line.builtIn!);
    return map;
  }, [profileSections]);

  // Lines that already have a by-sex or child range open with it showing.
  useEffect(() => {
    setExpandedKeys((previous) => {
      const next = new Set(previous);
      for (const [key, draft] of Object.entries(baseline)) if (hasSpecialRanges(draft)) next.add(key);
      return next.size === previous.size ? previous : next;
    });
  }, [baseline]);

  const changedKeys = Object.keys(edits).filter((key) => !sameRange(toEntry(key, edits[key]), toEntry(key, baseline[key] ?? EMPTY_DRAFT)));
  const invalidKeys = Object.keys(edits).filter((key) => draftErrors(edits[key]).length > 0);
  const isDirty = changedKeys.length > 0;

  useEffect(() => {
    if (!isDirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [isDirty]);

  const onChange = useCallback(
    (key: string, patch: Partial<RangeDraft>) => setEdits((previous) => ({ ...previous, [key]: { ...(previous[key] ?? baseline[key] ?? EMPTY_DRAFT), ...patch } })),
    [baseline],
  );
  const onToggle = useCallback(
    (key: string) =>
      setExpandedKeys((previous) => {
        const next = new Set(previous);
        if (next.has(key)) next.delete(key);
        else next.add(key);
        return next;
      }),
    [],
  );
  const onReset = useCallback(
    (key: string) => setEdits((previous) => ({ ...previous, [key]: builtInByKey.get(key) ?? EMPTY_DRAFT })),
    [builtInByKey],
  );

  function save() {
    const shownKeys = new Set(Object.keys(baseline));
    const entries: LabReferenceRangeEntry[] = [];
    for (const [key, base] of Object.entries(baseline)) {
      const draft = edits[key] ?? base;
      const builtIn = builtInByKey.get(key);
      // A profile line saves only when it differs from its built-in range, so a later change to
      // the built-in range still reaches it; a single test saves when anything is filled in.
      if (builtIn ? !sameRange(toEntry(key, draft), toEntry(key, builtIn)) : !isBlank(draft)) entries.push(toEntry(key, draft));
    }
    // Ranges for tests not listed here now (deactivated since) are kept as they are.
    for (const entry of savedEntries) if (!shownKeys.has(entry.key)) entries.push(entry);
    saveMutation.mutate({ entries }, { onSuccess: () => setEdits({}) });
  }

  const sampleOptions = useMemo(() => [ALL_SAMPLES, ...new Set(singleTests.map((test) => test.sampleType)), NOT_SET_FILTER], [singleTests]);
  const visibleSingleTests = singleTests.filter((test) => {
    if (search.trim() && !test.label.toLowerCase().includes(search.trim().toLowerCase())) return false;
    if (sample === NOT_SET_FILTER) return isBlank(edits[test.key] ?? baseline[test.key] ?? EMPTY_DRAFT);
    return sample === ALL_SAMPLES || test.sampleType === sample;
  });
  const singleSetCount = singleTests.filter((test) => !isBlank(edits[test.key] ?? baseline[test.key] ?? EMPTY_DRAFT)).length;

  const isLoading = rangesQuery.isPending || labQuery.isPending || categoriesQuery.isPending;
  const loadError = rangesQuery.isError || labQuery.isError || categoriesQuery.isError;
  const savedAt = rangesQuery.data?.savedAt;

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Ruler}
        title="Reference Ranges"
        subtitle="The normal ranges and units the result forms fill in. A change applies to results entered from now on; reports already saved keep their ranges."
        backTo="/diagnostics/lab/dashboard"
        backLabel="Back to Laboratory Workflow"
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        {isLoading && (
          <div className="flex items-center justify-center gap-2 py-10 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Loading reference ranges…
          </div>
        )}

        {!isLoading && loadError && (
          <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
            The reference ranges or the lab test list could not be loaded. Please refresh the page.
          </p>
        )}

        {!isLoading && !loadError && (
          <>
            <div className="sticky top-0 z-10 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card px-4 py-2.5 shadow-sm">
              <p className="text-xs text-muted-foreground">
                {readOnly
                  ? 'You can view these ranges. Changing them needs permission to verify lab results.'
                  : savedAt
                    ? `Last saved ${new Date(savedAt).toLocaleString('en-IN')}.`
                    : 'Not saved yet: the result forms use the built-in profile ranges, and single tests have none.'}
              </p>
              {!readOnly && (
                <div className="flex items-center gap-2">
                  {saveMutation.isSuccess && !isDirty && <span className="text-xs text-success">Ranges saved.</span>}
                  {isDirty && (
                    <span className="text-xs text-muted-foreground">
                      {changedKeys.length} {changedKeys.length === 1 ? 'line' : 'lines'} changed
                    </span>
                  )}
                  <Button type="button" variant="outline" size="sm" disabled={!isDirty || saveMutation.isPending} onClick={() => setEdits({})}>
                    Discard Changes
                  </Button>
                  <Button type="button" size="sm" disabled={!isDirty || invalidKeys.length > 0 || saveMutation.isPending} onClick={save}>
                    {saveMutation.isPending ? 'Saving…' : 'Save Ranges'}
                  </Button>
                </div>
              )}
            </div>

            {invalidKeys.length > 0 && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                Fix the {invalidKeys.length === 1 ? 'line' : `${invalidKeys.length} lines`} marked in red before saving.
              </p>
            )}
            {saveMutation.isError && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {saveMutation.error instanceof Error ? saveMutation.error.message : 'The ranges could not be saved.'}
              </p>
            )}

            <Tabs value={activeTab} onValueChange={setActiveTab}>
              <TabsList>
                <TabsTrigger value="profiles">Profiles</TabsTrigger>
                <TabsTrigger value="single">
                  Single Tests ({singleSetCount} of {singleTests.length} set)
                </TabsTrigger>
              </TabsList>

              <TabsContent value="profiles" className="mt-4 flex flex-col gap-4">
                <p className="text-xs text-muted-foreground">
                  Tests entered together on one form. Each line starts from its built-in range; change it here to use your own.
                </p>
                {profileSections.map(({ template, lines }) => (
                  <section key={template.code} className="flex flex-col gap-2">
                    <h2 className="text-sm font-semibold tracking-wide text-foreground">{template.title}</h2>
                    <RangeTable
                      lines={lines}
                      drafts={edits}
                      baseline={baseline}
                      expanded={expandedKeys}
                      readOnly={readOnly}
                      onChange={onChange}
                      onToggle={onToggle}
                      onReset={onReset}
                    />
                  </section>
                ))}
              </TabsContent>

              <TabsContent value="single" className="mt-4 flex flex-col gap-3">
                <p className="text-xs text-muted-foreground">
                  Every other lab test. A test with a range here gets its unit and range filled in on the result form. Tests in a profile are on the
                  Profiles tab; packages are entered on their own tests.
                </p>
                <div className="flex flex-wrap items-center gap-2">
                  <div className="relative w-full max-w-xs">
                    <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                    <Input
                      aria-label="Search tests"
                      placeholder="Search tests"
                      value={search}
                      onChange={(event) => setSearch(event.target.value)}
                      className="h-9 pl-8"
                    />
                  </div>
                  <div className="flex flex-wrap gap-1.5">
                    {sampleOptions.map((option) => (
                      <Button
                        key={option}
                        type="button"
                        size="sm"
                        variant={sample === option ? 'default' : 'outline'}
                        className="h-8"
                        onClick={() => setSample(option)}
                      >
                        {option}
                      </Button>
                    ))}
                  </div>
                </div>
                {visibleSingleTests.length === 0 ? (
                  <p className="rounded-lg border border-dashed border-border py-10 text-center text-sm text-muted-foreground">No tests match.</p>
                ) : (
                  <RangeTable
                    lines={visibleSingleTests}
                    drafts={edits}
                    baseline={baseline}
                    expanded={expandedKeys}
                    readOnly={readOnly}
                    onChange={onChange}
                    onToggle={onToggle}
                    onReset={onReset}
                  />
                )}
              </TabsContent>
            </Tabs>
          </>
        )}
      </div>
    </div>
  );
}
