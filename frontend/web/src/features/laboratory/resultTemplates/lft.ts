import type { RangeSet, ResultTemplate } from './types';

/**
 * Liver Function Test — the pilot template (ADR-206). Rows, units, decimals and ranges follow
 * the lab review sheet sent on 6 Dec 2026 ("LHS Lab Result Templates - review 2026-12-06");
 * the ranges are standard adult ranges awaiting the lab in-charge's confirmation, and are only
 * the built-in ones: a range the lab saves on Laboratory Workflow → Reference Ranges replaces
 * them (ADR-208). Member test names are the LHS Masters names of the LFT package's tests,
 * matched exactly (case and spacing ignored).
 */

const range = (low: string, high: string): RangeSet => ({ all: { low, high } });

export const LFT_TEMPLATE: ResultTemplate = {
  code: 'LFT',
  title: 'LIVER FUNCTION TEST',
  sampleType: 'Serum',
  members: [
    {
      testName: 'Bilirubin (Total+Direct)',
      rows: [
        { key: 'tbil', label: 'Total Bilirubin', unit: 'mg/dl', decimals: 2, defaultRange: range('0.2', '1.2') },
        { key: 'dbil', label: 'Direct Bilirubin', unit: 'mg/dl', decimals: 2, defaultRange: range('0.0', '0.3') },
        {
          key: 'ibil',
          label: 'Indirect Bilirubin',
          unit: 'mg/dl',
          decimals: 2,
          defaultRange: range('0.2', '0.9'),
          calc: { inputs: ['tbil', 'dbil'], compute: (v) => v.tbil - v.dbil, formula: 'Total − Direct' },
        },
      ],
    },
    {
      testName: 'S G O T',
      rows: [{ key: 'sgot', label: 'SGOT (AST)', unit: 'U/L', decimals: 1, defaultRange: range('5', '40') }],
    },
    {
      testName: 'S G P T',
      rows: [{ key: 'sgpt', label: 'SGPT (ALT)', unit: 'U/L', decimals: 1, defaultRange: range('5', '40') }],
    },
    {
      testName: 'Alk.Phosphatase',
      rows: [
        {
          key: 'alp',
          label: 'Alkaline Phosphatase',
          unit: 'U/L',
          decimals: 1,
          // Children 1–15 yrs, then adults by sex; an infant or an unknown age gets the text.
          defaultRange: { male: { low: '40', high: '129' }, female: { low: '35', high: '104' }, child: { low: '100', high: '400' } },
        },
      ],
    },
    {
      testName: 'Protein',
      rows: [{ key: 'tp', label: 'Total Protein', unit: 'g/dl', decimals: 2, defaultRange: range('6.0', '8.3') }],
    },
    {
      testName: 'Albumin',
      rows: [{ key: 'alb', label: 'Albumin', unit: 'g/dl', decimals: 2, defaultRange: range('3.5', '5.2') }],
    },
    {
      testName: 'A/G Ratio',
      rows: [
        {
          key: 'glob',
          label: 'Globulin',
          unit: 'g/dl',
          decimals: 2,
          defaultRange: range('2.0', '3.5'),
          calc: { inputs: ['tp', 'alb'], compute: (v) => v.tp - v.alb, formula: 'Total Protein − Albumin' },
        },
        {
          key: 'agr',
          label: 'A/G Ratio',
          unit: null,
          decimals: 2,
          defaultRange: range('1.0', '2.2'),
          calc: { inputs: ['alb', 'glob'], compute: (v) => (v.glob > 0 ? v.alb / v.glob : null), formula: 'Albumin ÷ Globulin' },
        },
      ],
    },
  ],
};
