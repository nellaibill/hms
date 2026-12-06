import { fixedRange, rangeText } from './templateMath';
import type { PatientRangeContext, ResolvedRange, ResultTemplate } from './types';

/**
 * Liver Function Test — the pilot template (ADR-206). Rows, units, decimals and ranges follow
 * the lab review sheet sent on 6 Dec 2026 ("LHS Lab Result Templates - review 2026-12-06");
 * the ranges are standard adult ranges awaiting the lab in-charge's confirmation. Member test
 * names are the LHS Masters names of the LFT package's tests, matched exactly (case and spacing
 * ignored).
 */

function alkalinePhosphataseRange({ ageYears, gender }: PatientRangeContext): ResolvedRange {
  if (ageYears !== null && ageYears >= 1 && ageYears <= 15) return fixedRange(100, 400, 0);
  if (ageYears !== null && ageYears >= 16) {
    if (gender === 'Male') return fixedRange(40, 129, 0);
    if (gender === 'Female') return fixedRange(35, 104, 0);
  }
  return { low: null, high: null, text: `M ${rangeText(40, 129, 0)}; F ${rangeText(35, 104, 0)}` };
}

export const LFT_TEMPLATE: ResultTemplate = {
  code: 'LFT',
  title: 'LIVER FUNCTION TEST',
  sampleType: 'Serum',
  members: [
    {
      testName: 'Bilirubin (Total+Direct)',
      rows: [
        { key: 'tbil', label: 'Total Bilirubin', unit: 'mg/dl', decimals: 2, range: () => fixedRange(0.2, 1.2, 1) },
        { key: 'dbil', label: 'Direct Bilirubin', unit: 'mg/dl', decimals: 2, range: () => fixedRange(0, 0.3, 1) },
        {
          key: 'ibil',
          label: 'Indirect Bilirubin',
          unit: 'mg/dl',
          decimals: 2,
          range: () => fixedRange(0.2, 0.9, 1),
          calc: { inputs: ['tbil', 'dbil'], compute: (v) => v.tbil - v.dbil, formula: 'Total − Direct' },
        },
      ],
    },
    {
      testName: 'S G O T',
      rows: [{ key: 'sgot', label: 'SGOT (AST)', unit: 'U/L', decimals: 1, range: () => fixedRange(5, 40, 0) }],
    },
    {
      testName: 'S G P T',
      rows: [{ key: 'sgpt', label: 'SGPT (ALT)', unit: 'U/L', decimals: 1, range: () => fixedRange(5, 40, 0) }],
    },
    {
      testName: 'Alk.Phosphatase',
      rows: [{ key: 'alp', label: 'Alkaline Phosphatase', unit: 'U/L', decimals: 1, range: alkalinePhosphataseRange }],
    },
    {
      testName: 'Protein',
      rows: [{ key: 'tp', label: 'Total Protein', unit: 'g/dl', decimals: 2, range: () => fixedRange(6, 8.3, 1) }],
    },
    {
      testName: 'Albumin',
      rows: [{ key: 'alb', label: 'Albumin', unit: 'g/dl', decimals: 2, range: () => fixedRange(3.5, 5.2, 1) }],
    },
    {
      testName: 'A/G Ratio',
      rows: [
        {
          key: 'glob',
          label: 'Globulin',
          unit: 'g/dl',
          decimals: 2,
          range: () => fixedRange(2, 3.5, 1),
          calc: { inputs: ['tp', 'alb'], compute: (v) => v.tp - v.alb, formula: 'Total Protein − Albumin' },
        },
        {
          key: 'agr',
          label: 'A/G Ratio',
          unit: null,
          decimals: 2,
          range: () => fixedRange(1, 2.2, 1),
          calc: { inputs: ['alb', 'glob'], compute: (v) => (v.glob > 0 ? v.alb / v.glob : null), formula: 'Albumin ÷ Globulin' },
        },
      ],
    },
  ],
};
