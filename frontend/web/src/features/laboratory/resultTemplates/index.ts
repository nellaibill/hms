import { LAB_TEMPLATES } from './labTemplates';
import type { LabOrderItem } from '../types';
import type { ResultRowSpec, ResultTemplate, TemplateMember } from './types';

export * from './referenceRanges';
export * from './templateMath';
export * from './types';
export { LFT_TEMPLATE } from './labTemplates';

/** Every in-house test's template (ADR-209), in report order. */
export const RESULT_TEMPLATES: ResultTemplate[] = LAB_TEMPLATES;

/** Each result line once, in report order (a profile billed as one test reuses section lines). */
export const ALL_RESULT_LINES: ResultRowSpec[] = [
  ...new Map(RESULT_TEMPLATES.flatMap((template) => template.members.flatMap((member) => member.rows)).map((row) => [row.key, row])).values(),
];

export const normaliseTestName = (name: string) => name.trim().replace(/\s+/g, ' ').toLowerCase();

export interface TemplateMatch {
  template: ResultTemplate;
  /** Each billed item that matched, with the template part it fills, in template order. */
  entries: { item: LabOrderItem; member: TemplateMember }[];
}

/**
 * Groups an order's items under the template whose member names match their billed test names.
 * Items that match no template are left to the existing free-text result form.
 */
export function matchResultTemplates(items: LabOrderItem[]): { matches: TemplateMatch[]; unmatched: LabOrderItem[] } {
  const matched = new Set<string>();
  const matches: TemplateMatch[] = [];

  for (const template of RESULT_TEMPLATES) {
    const entries: TemplateMatch['entries'] = [];
    for (const member of template.members) {
      const item = items.find((candidate) => !matched.has(candidate.id) && normaliseTestName(candidate.testName) === normaliseTestName(member.testName));
      if (item) {
        matched.add(item.id);
        entries.push({ item, member });
      }
    }
    if (entries.length > 0) matches.push({ template, entries });
  }

  return { matches, unmatched: items.filter((item) => !matched.has(item.id)) };
}
