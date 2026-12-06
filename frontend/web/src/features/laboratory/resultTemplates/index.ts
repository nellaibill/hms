import { LFT_TEMPLATE } from './lft';
import type { LabOrderItem } from '../types';
import type { ResultTemplate, TemplateMember } from './types';

export * from './referenceRanges';
export * from './templateMath';
export * from './types';
export { LFT_TEMPLATE } from './lft';

/** The pilot ships one template; the rest come from the lab's corrected review sheet. */
export const RESULT_TEMPLATES: ResultTemplate[] = [LFT_TEMPLATE];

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
