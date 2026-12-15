import { Loader2, RotateCcw, Ruler, Search, Users, X } from 'lucide-react';
import { Fragment, memo, useCallback, useEffect, useMemo, useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useAuth } from '@/features/auth/AuthContext';
import { useAllDiagnosticServicesQuery, useDiagnosticCategoriesQuery } from '@/features/diagnostics';
import {
  CENTRAL_LAB_BACK,
  CHILD_AGE_YEARS,
  RANGES_BY_SEX_AND_AGE,
  RESULT_TEMPLATES,
  labAccess,
  lineRangeKey,
  normaliseTestName,
  parseResult,
  resolveRange,
  sameRange,
  serviceRangeKey,
  useLabBackLink,
  useLabReferenceRangesQuery,
  useSaveLabReferenceRangesMutation,
  type LabReferenceRangeEntry,
  type ResultRowSpec,
} from '@/features/laboratory';
import { cn } from '@/lib/utils';

/**
 * Laboratory Workflow → Reference Ranges (ADR-208, ADR-209): where the lab sets the normal ranges
 * and units the result forms fill in. One tab per report section (Haematology, Blood Sugar, Liver
 * Function Test…) holds that section's result lines, which start from their built-in ranges; the
 * profile-only lines (sent-out results, synovial fluid) have their own tab, and "Sent-out Tests"
 * holds every other active lab test, which has no range until one is set here. A search box
 * finds a test in any tab. A change applies to results entered from now on — results already
 * saved keep the range they were saved with.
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
/** The longest printed text (as the server's LabReferenceRangesRequestValidator.MaxTextLength). */
const PRINTED_TEXT_MAX = 2000;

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
  if (draft.text.trim().length > PRINTED_TEXT_MAX) errors.push(`Printed text: ${PRINTED_TEXT_MAX} characters at most.`);
  return errors;
}

/** How the line prints on the report — e.g. "Up to 5", or the printed text. */
function printsAs(draft: RangeDraft): string {
  return resolveRange(toEntry('', draft), { ageYears: null, gender: null }).text;
}

interface LineSpec {
  key: string;
  label: string;
  detail?: string;
  /** Typed figures get H / L from Low – High; picked or typed words ("Nil") use the printed text only. */
  numeric: boolean;
  /** Template lines only: the built-in unit and range. */
  builtIn?: RangeDraft;
  /** The billed test, when it has several lines (Differential Count): shown as a heading row. */
  group?: string;
  /** Sent-out tests: for the sample filter. */
  sampleType?: string;
}

interface Section {
  id: string;
  /** Tab name. */
  name: string;
  description: string;
  lines: LineSpec[];
  /** The sent-out tests tab: no built-in ranges, sample filter. */
  sentOut?: boolean;
}

interface RangeLineProps {
  line: LineSpec;
  draft: RangeDraft;
  /** Template line: differs from its built-in range. */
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

// Memoised: only the line being typed in re-renders.
const RangeLine = memo(function RangeLine({ line, draft, changed, unsaved, expanded, readOnly, onChange, onToggle, onReset }: RangeLineProps) {
  const change = (patch: Partial<RangeDraft>) => onChange(line.key, patch);
  const errors = draftErrors(draft);
  const preview = printsAs(draft);
  const special = hasSpecialRanges(draft);
  const specialCount = (['male', 'female', 'child'] as const).filter((prefix) => draft[`${prefix}Low`].trim() || draft[`${prefix}High`].trim()).length;
  // A by-sex / age range saved before the switch was turned off stays visible, so it can be cleared.
  const showSpecial = expanded && (RANGES_BY_SEX_AND_AGE || special);
  const columns = RANGES_BY_SEX_AND_AGE ? 6 : 5;

  return (
    <>
      <tr className={cn(unsaved && 'bg-primary/5')}>
        <td className="px-3 py-1.5 align-top">
          <div className="font-medium text-foreground">{line.label}</div>
          {line.detail && <div className="text-[11px] text-muted-foreground">{line.detail}</div>}
        </td>
        <td className="px-3 py-1.5 align-top">
          <Input
            aria-label={`${line.label} unit`}
            value={draft.unit}
            disabled={readOnly}
            onChange={(event) => change({ unit: event.target.value })}
            className="h-8 w-24 text-sm"
          />
        </td>
        <td className="px-3 py-1.5 align-top">
          {line.numeric || draft.allLow.trim() || draft.allHigh.trim() ? (
            <BoundsInputs prefix="all" draft={draft} label={`${line.label} normal range`} readOnly={readOnly} onChange={change} />
          ) : (
            <span className="text-[11px] text-muted-foreground">Picked / typed result</span>
          )}
        </td>
        <td className="px-3 py-1.5 align-top">
          {/* ADR-256: several lines, as typed: Enter starts a new line and each line prints on its
              own line (e.g. "Male: 1.24 - 8.68", then "Female Follicular: 1.90 - 12.50"). The box
              grows to show all of it. */}
          <textarea
            aria-label={`${line.label} printed text`}
            title="Enter starts a new line; each line prints on its own line"
            placeholder={line.numeric ? 'Blank: prints the range' : 'e.g. Negative'}
            value={draft.text}
            disabled={readOnly}
            rows={Math.max(1, draft.text.split('\n').length)}
            onChange={(event) => change({ text: event.target.value })}
            className="flex w-full resize-none rounded-md border border-input bg-background px-3 text-foreground shadow-sm transition-colors [field-sizing:content] placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background disabled:cursor-not-allowed disabled:opacity-50 min-h-8 min-w-40 py-1 text-sm"
          />
          {preview && <div className="mt-0.5 whitespace-pre-line text-[11px] text-muted-foreground">Prints: {preview}</div>}
        </td>
        {RANGES_BY_SEX_AND_AGE && (
          <td className="px-3 py-1.5 align-top">
            <Button type="button" variant={expanded ? 'secondary' : 'outline'} size="sm" className="h-8 gap-1.5" onClick={() => onToggle(line.key)}>
              <Users className="h-3.5 w-3.5" />
              Sex / age{specialCount > 0 ? ` (${specialCount})` : ''}
            </Button>
          </td>
        )}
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
      {showSpecial && (
        <tr className={cn(unsaved && 'bg-primary/5')}>
          <td />
          <td colSpan={columns - 1} className="px-3 pb-2">
            <div className="flex flex-wrap items-center gap-x-5 gap-y-2 rounded-md border border-dashed border-border px-3 py-2">
              {(['male', 'female', 'child'] as const).map((prefix) => (
                <div key={prefix} className="flex items-center gap-2">
                  <span className="text-xs font-medium text-muted-foreground">{BOUND_LABELS[prefix]}</span>
                  <BoundsInputs prefix={prefix} draft={draft} label={`${line.label} ${BOUND_LABELS[prefix]}`} readOnly={readOnly} onChange={change} />
                </div>
              ))}
              <p className="w-full text-[11px] text-muted-foreground">
                {RANGES_BY_SEX_AND_AGE
                  ? `Used instead of the normal range for that patient. With a child range set, a patient under ${CHILD_AGE_YEARS.min} year or of unknown age gets the ranges printed as text, with no H / L.`
                  : 'Ranges by sex and age are switched off: clear these boxes and put both ranges in the printed text instead (e.g. "M 13 - 17; F 12 - 15").'}
              </p>
            </div>
          </td>
        </tr>
      )}
      {errors.length > 0 && (
        <tr>
          <td />
          <td colSpan={columns - 1} className="px-3 pb-2 text-xs text-destructive" role="alert">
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
  const columns = RANGES_BY_SEX_AND_AGE ? 6 : 5;
  return (
    <div className="overflow-x-auto rounded-md border border-border">
      <table className="w-full text-sm">
        <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
          <tr>
            <th className="px-3 py-2">Test</th>
            <th className="px-3 py-2">Unit</th>
            <th className="whitespace-nowrap px-3 py-2" title="Low – High: a result outside it is marked H or L">
              Normal Range
            </th>
            <th className="whitespace-nowrap px-3 py-2" title="Printed on the report instead of Low – High, which still decide H / L">
              Printed Text
            </th>
            {RANGES_BY_SEX_AND_AGE && <th className="px-3 py-2">By Sex / Age</th>}
            <th className="px-3 py-2" />
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {lines.map((line, index) => {
            const base = baseline[line.key] ?? EMPTY_DRAFT;
            const draft = drafts[line.key] ?? base;
            const startsGroup = line.group && line.group !== lines[index - 1]?.group;
            return (
              <Fragment key={line.key}>
                {startsGroup && (
                  <tr className="bg-muted/40">
                    <td colSpan={columns} className="px-3 py-1 text-xs font-medium text-muted-foreground">
                      {line.group}
                    </td>
                  </tr>
                )}
                <RangeLine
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
              </Fragment>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

const ALL_SAMPLES = 'All samples';
const NOT_SET_FILTER = 'Not set yet';
const SENT_OUT_ID = 'sent-out';

const titleCase = (text: string) =>
  text
    .toLowerCase()
    .replace(/\b[a-z]/g, (letter) => letter.toUpperCase())
    .replace(/\bLft\b/, 'LFT');

function templateLine(row: ResultRowSpec, group?: string): LineSpec {
  return {
    key: lineRangeKey(row),
    label: row.label,
    detail: row.calc ? `Worked out: ${row.calc.formula}` : undefined,
    numeric: (row.kind ?? 'number') === 'number',
    builtIn: toDraft(row.defaultRange, row.unit),
    group,
  };
}

// Each report section is a tab; the lines only the profiles billed as one test have (sent-out
// results, synovial fluid) share one more tab. Every line is in exactly one tab.
const TEMPLATE_SECTIONS: Section[] = (() => {
  const sections: Section[] = RESULT_TEMPLATES.filter((template) => !template.billedAsOneTest).map((template) => ({
    id: template.code,
    name: titleCase(template.title),
    description: template.description,
    lines: template.members.flatMap((member) => member.rows.map((row) => templateLine(row, member.rows.length > 1 ? member.testName : undefined))),
  }));
  const listed = new Set(sections.flatMap((section) => section.lines.map((line) => line.key)));
  const profileLines = new Map<string, LineSpec>();
  for (const template of RESULT_TEMPLATES.filter((candidate) => candidate.billedAsOneTest)) {
    for (const row of template.members.flatMap((member) => member.rows)) {
      const key = lineRangeKey(row);
      if (listed.has(key)) continue;
      const existing = profileLines.get(key);
      const inProfile = titleCase(template.title);
      profileLines.set(key, existing ? { ...existing, detail: `${existing.detail}, ${inProfile}` } : { ...templateLine(row), detail: `In ${inProfile}` });
    }
  }
  sections.push({
    id: 'profiles',
    name: 'Package Profiles',
    description:
      'Lines only the packages billed as one test have. ANC, Fever, Labour and the other packages also use the section lines: a range changed in a section applies there too.',
    lines: [...profileLines.values()],
  });
  return sections;
})();

export default function LabReferenceRangesPage() {
  const { hasPermission } = useAuth();
  const readOnly = !labAccess(hasPermission).canVerify;
  // Opened from the Laboratory Workflow → back there; from Central Laboratory's card → back there.
  const back = useLabBackLink(CENTRAL_LAB_BACK);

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
  const [activeId, setActiveId] = useState(TEMPLATE_SECTIONS[0].id);

  const savedEntries = useMemo(() => rangesQuery.data?.entries ?? [], [rangesQuery.data]);
  const savedByKey = useMemo(() => new Map(savedEntries.map((entry) => [entry.key, entry])), [savedEntries]);

  // Every active lab test but the packages (billed as one item) and the tests a section covers.
  const sentOutSection = useMemo<Section>(() => {
    const categoryNames = new Map((categoriesQuery.data?.items ?? []).map((category) => [category.id, category.name]));
    const inTemplates = new Set(RESULT_TEMPLATES.flatMap((template) => template.members.map((member) => normaliseTestName(member.testName))));
    const lines = (labQuery.data ?? [])
      .filter((service) => service.isActive)
      .filter((service) => !/^packages?$/i.test((categoryNames.get(service.categoryId) ?? '').trim()))
      .filter((service) => !inTemplates.has(normaliseTestName(service.name)))
      .sort((a, b) => (a.sortOrder ?? Number.MAX_SAFE_INTEGER) - (b.sortOrder ?? Number.MAX_SAFE_INTEGER) || a.name.localeCompare(b.name))
      .map<LineSpec>((service) => ({
        key: serviceRangeKey(service.id),
        label: service.name,
        detail: [service.sampleType, categoryNames.get(service.categoryId)].filter(Boolean).join(' · ') || undefined,
        numeric: true,
        sampleType: service.sampleType ?? 'No sample set',
      }));
    return {
      id: SENT_OUT_ID,
      name: 'Sent-out Tests',
      description:
        'Every other lab test — mostly sent out. A test with a range here gets its unit and range filled in on its result form; it has none until set.',
      lines,
      sentOut: true,
    };
  }, [labQuery.data, categoriesQuery.data]);

  const sections = useMemo(() => [...TEMPLATE_SECTIONS, sentOutSection], [sentOutSection]);
  const allLines = useMemo(() => sections.flatMap((section) => section.lines), [sections]);

  // What each line holds before any typing: the saved entry, else the built-in range (template
  // lines) or nothing (sent-out tests).
  const baseline = useMemo(() => {
    const result: Record<string, RangeDraft> = {};
    for (const line of allLines) {
      const saved = savedByKey.get(line.key);
      result[line.key] = saved ? toDraft(saved, line.builtIn?.unit) : (line.builtIn ?? EMPTY_DRAFT);
    }
    return result;
  }, [allLines, savedByKey]);

  const builtInByKey = useMemo(() => new Map(allLines.flatMap((line) => (line.builtIn ? [[line.key, line.builtIn] as const] : []))), [allLines]);

  // Lines that already have a by-sex or child range open with it showing.
  useEffect(() => {
    setExpandedKeys((previous) => {
      const next = new Set(previous);
      for (const [key, draft] of Object.entries(baseline)) if (hasSpecialRanges(draft)) next.add(key);
      return next.size === previous.size ? previous : next;
    });
  }, [baseline]);

  const draftOf = (key: string) => edits[key] ?? baseline[key] ?? EMPTY_DRAFT;
  const isChangedFromBase = (key: string) => key in edits && !sameRange(toEntry(key, edits[key]), toEntry(key, baseline[key] ?? EMPTY_DRAFT));
  const changedKeys = Object.keys(edits).filter(isChangedFromBase);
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
      // A template line saves only when it differs from its built-in range, so a later change to
      // the built-in range still reaches it; a sent-out test saves when anything is filled in.
      if (builtIn ? !sameRange(toEntry(key, draft), toEntry(key, builtIn)) : !isBlank(draft)) entries.push(toEntry(key, draft));
    }
    // Ranges for tests not listed here now (deactivated since) are kept as they are.
    for (const entry of savedEntries) if (!shownKeys.has(entry.key)) entries.push(entry);
    saveMutation.mutate({ entries }, { onSuccess: () => setEdits({}) });
  }

  // Per tab: lines changed from built-in (or set, for sent-out tests) and lines typed in unsaved.
  const tabCounts = (section: Section) => {
    let changed = 0;
    let unsaved = 0;
    for (const line of section.lines) {
      const draft = draftOf(line.key);
      if (line.builtIn ? !sameRange(toEntry('', draft), toEntry('', line.builtIn)) : !isBlank(draft)) changed += 1;
      if (isChangedFromBase(line.key)) unsaved += 1;
    }
    return { changed, unsaved };
  };

  const query = search.trim().toLowerCase();
  const matches = (line: LineSpec) => !query || line.label.toLowerCase().includes(query) || (line.detail ?? '').toLowerCase().includes(query);
  const active = sections.find((section) => section.id === activeId) ?? sections[0];

  const sampleOptions = useMemo(() => [ALL_SAMPLES, ...new Set(sentOutSection.lines.map((line) => line.sampleType!)), NOT_SET_FILTER], [sentOutSection]);
  const sentOutFilter = (line: LineSpec) => {
    if (sample === NOT_SET_FILTER) return isBlank(draftOf(line.key));
    return sample === ALL_SAMPLES || line.sampleType === sample;
  };

  const resetSection = (section: Section) =>
    setEdits((previous) => {
      const next = { ...previous };
      for (const line of section.lines) if (line.builtIn) next[line.key] = line.builtIn;
      return next;
    });

  const isLoading = rangesQuery.isPending || labQuery.isPending || categoriesQuery.isPending;
  const loadError = rangesQuery.isError || labQuery.isError || categoriesQuery.isError;
  const savedAt = rangesQuery.data?.savedAt;

  const table = (lines: LineSpec[]) => (
    <RangeTable lines={lines} drafts={edits} baseline={baseline} expanded={expandedKeys} readOnly={readOnly} onChange={onChange} onToggle={onToggle} onReset={onReset} />
  );

  function sectionBody(section: Section) {
    const lines = section.sentOut ? section.lines.filter(sentOutFilter) : section.lines;
    const { changed } = tabCounts(section);
    return (
      <div className="flex flex-col gap-3">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <h2 className="text-base font-semibold text-foreground">{section.name}</h2>
            <p className="text-xs text-muted-foreground">{section.description}</p>
          </div>
          {!section.sentOut && !readOnly && changed > 0 && (
            <Button type="button" variant="outline" size="sm" className="h-8 gap-1.5" onClick={() => resetSection(section)}>
              <RotateCcw className="h-3.5 w-3.5" />
              All back to built-in
            </Button>
          )}
        </div>
        {section.sentOut && (
          <div className="flex flex-wrap gap-1.5">
            {sampleOptions.map((option) => (
              <Button key={option} type="button" size="sm" variant={sample === option ? 'default' : 'outline'} className="h-8" onClick={() => setSample(option)}>
                {option}
              </Button>
            ))}
          </div>
        )}
        {lines.length === 0 ? (
          <p className="rounded-lg border border-dashed border-border py-10 text-center text-sm text-muted-foreground">No tests match.</p>
        ) : (
          table(lines)
        )}
      </div>
    );
  }

  function searchResults() {
    const groups = sections.map((section) => ({ section, lines: section.lines.filter(matches) })).filter((group) => group.lines.length > 0);
    if (groups.length === 0) {
      return <p className="rounded-lg border border-dashed border-border py-10 text-center text-sm text-muted-foreground">No test matches “{search.trim()}”.</p>;
    }
    return (
      <div className="flex flex-col gap-5">
        {groups.map(({ section, lines }) => (
          <section key={section.id} className="flex flex-col gap-2">
            <h2 className="text-sm font-semibold tracking-wide text-foreground">
              {section.name} <span className="font-normal text-muted-foreground">({lines.length})</span>
            </h2>
            {table(lines)}
          </section>
        ))}
      </div>
    );
  }

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Ruler}
        title="Reference Ranges"
        subtitle="The normal ranges and units the result forms fill in. A change applies to results entered from now on; reports already saved keep their ranges."
        backTo={back.backTo}
        backLabel={back.backLabel}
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
              <div className="relative w-full max-w-sm">
                <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input aria-label="Search all tests" placeholder="Search any test, e.g. SGPT" value={search} onChange={(event) => setSearch(event.target.value)} className="h-9 pl-8 pr-8" />
                {search && (
                  <button
                    type="button"
                    aria-label="Clear search"
                    onClick={() => setSearch('')}
                    className="absolute right-2 top-1/2 -translate-y-1/2 rounded p-0.5 text-muted-foreground hover:text-foreground"
                  >
                    <X className="h-4 w-4" />
                  </button>
                )}
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-xs text-muted-foreground">
                  {readOnly
                    ? 'View only: changing ranges needs permission to verify lab results.'
                    : isDirty
                      ? `${changedKeys.length} ${changedKeys.length === 1 ? 'line' : 'lines'} not saved yet`
                      : saveMutation.isSuccess
                        ? 'Ranges saved.'
                        : savedAt
                          ? `Last saved ${new Date(savedAt).toLocaleString('en-IN')}`
                          : 'Using the built-in ranges'}
                </span>
                {!readOnly && (
                  <>
                    <Button type="button" variant="outline" size="sm" disabled={!isDirty || saveMutation.isPending} onClick={() => setEdits({})}>
                      Discard Changes
                    </Button>
                    <Button type="button" size="sm" disabled={!isDirty || invalidKeys.length > 0 || saveMutation.isPending} onClick={save}>
                      {saveMutation.isPending ? 'Saving…' : 'Save Ranges'}
                    </Button>
                  </>
                )}
              </div>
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

            <div className="flex flex-col gap-4 lg:flex-row lg:items-start">
              <nav aria-label="Report sections" className="flex flex-wrap gap-1.5 lg:sticky lg:top-16 lg:w-56 lg:shrink-0 lg:flex-col lg:gap-0.5 lg:rounded-lg lg:border lg:border-border lg:bg-card lg:p-1.5">
                {sections.map((section) => {
                  const { changed, unsaved } = tabCounts(section);
                  const found = query ? section.lines.filter(matches).length : null;
                  const selected = !query && section.id === active.id;
                  return (
                    <button
                      key={section.id}
                      type="button"
                      aria-current={selected ? 'page' : undefined}
                      onClick={() => {
                        setSearch('');
                        setActiveId(section.id);
                      }}
                      className={cn(
                        'flex items-center justify-between gap-2 rounded-md border border-border px-2.5 py-1.5 text-left text-sm transition-colors lg:border-transparent',
                        selected ? 'bg-sidebar-active font-medium text-sidebar-active-foreground' : 'text-foreground hover:bg-muted',
                        found === 0 && 'opacity-50',
                      )}
                    >
                      <span className="truncate">{section.name}</span>
                      <span className="flex shrink-0 items-center gap-1 text-[11px]">
                        {found !== null ? (
                          <span>{found}</span>
                        ) : (
                          <>
                            {unsaved > 0 && <span className="h-2 w-2 rounded-full bg-primary" title={`${unsaved} not saved yet`} />}
                            <span className={cn(!selected && 'text-muted-foreground')} title={section.sentOut ? 'Ranges set / tests' : 'Lines changed / lines'}>
                              {changed > 0 ? `${changed}/` : ''}
                              {section.lines.length}
                            </span>
                          </>
                        )}
                      </span>
                    </button>
                  );
                })}
              </nav>

              <div className="min-w-0 flex-1">{query ? searchResults() : sectionBody(active)}</div>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
