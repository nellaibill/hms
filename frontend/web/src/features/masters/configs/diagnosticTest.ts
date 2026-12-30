import { FlaskConical } from 'lucide-react';
import type { MasterEntityConfig } from '../engine/types';

export const DIAGNOSTIC_TEST_SERVICE_TYPE_OPTIONS = [
  { value: 'Laboratory', label: 'Laboratory' },
  { value: 'Radiology', label: 'Radiology' },
  { value: 'Procedure', label: 'Procedure' },
  { value: 'Injection', label: 'Injection' },
  { value: 'File', label: 'File' },
];

export const diagnosticTestConfig: MasterEntityConfig = {
  key: 'diagnosticTest',
  label: 'Diagnostic Test',
  labelPlural: 'Diagnostic Tests',
  description: 'Billable laboratory/radiology tests, packages, procedures, injections, and files with their standard price — feeds Billing’s Laboratory, Radiology, Procedure, Injection, and File sections.',
  icon: FlaskConical,
  section: 'Hospital Reference Data',
  nameField: 'name',
  // ADR-161: only a procedure takes a doctor's charge at billing (the API keeps it off otherwise).
  validateForm: (values) =>
    values.doctorChargeAtBilling === true && values.serviceType !== 'Procedure'
      ? "Only a procedure can take a doctor's charge at billing. Untick it, or set Service Type to Procedure."
      : undefined,
  fields: [
    // skipUniquenessCheck: the same test name can legitimately appear twice (e.g. priced
    // in-house and again for an outsourced/reference-lab variant) — the backend's real
    // uniqueness scope is (name, serviceType, isOutsourced), not name alone.
    { key: 'name', label: 'Test Name', type: 'text', required: true, skipUniquenessCheck: true },
    // Starts on Injection (ADR-265): only the Price List's "Add injection or file" opens the new form.
    { key: 'serviceType', label: 'Service Type', type: 'select', options: DIAGNOSTIC_TEST_SERVICE_TYPE_OPTIONS, required: true, defaultValue: 'Injection' },
    { key: 'category', label: 'Category', type: 'text', placeholder: 'e.g. Haematology, Cardiology, Package', helpText: 'Informational grouping only (Haematology, Biochemistry, Package, etc.).' },
    { key: 'price', label: 'Price (₹)', type: 'decimal', required: true, min: 0, step: 1 },
    {
      key: 'doctorCharge',
      label: "Doctor's share (₹)",
      type: 'decimal',
      min: 0,
      step: 1,
      defaultValue: 0,
      showInTable: false,
      helpText:
        "Procedures and injections (ADR-169/172): the doctor's part of the price; the Running Cost is then the hospital's. Not used for a procedure whose doctor's charge is entered at billing.",
    },
    {
      key: 'costPrice',
      label: 'Running Cost (₹)',
      type: 'decimal',
      min: 0,
      step: 1,
      defaultValue: 0,
      helpText: 'What it costs the hospital to run this test once (reagents, consumables, allocated overhead) — used to calculate profit margin. Leave 0 if not yet costed.',
    },
    {
      key: 'doctorChargeAtBilling',
      label: "Doctor's charge entered at billing",
      type: 'boolean',
      defaultValue: false,
      helpText:
        "Procedures only. The counter enters the doctor's charge when billing it; it's added on top of the price and all of it goes to the doctor. The Running Cost stays the hospital's.",
    },
    { key: 'isOutsourced', label: 'Outsourced to Reference Lab', type: 'boolean', defaultValue: false },
    { key: 'referenceLab', label: 'Reference Lab', type: 'text', placeholder: 'e.g. Q-LAB, ANDERSON', helpText: 'Only relevant when outsourced.' },
    {
      key: 'sortOrder',
      label: 'List order',
      type: 'number',
      min: 1,
      max: 99999,
      step: 1,
      placeholder: 'e.g. 10',
      helpText: 'Where it sits in the Price List, as in the tariff sheet — lower comes first. Leave blank to list it at the end of its section. Injection Billing lists injections in this order too.',
    },
  ],
  extraColumns: [
    {
      key: 'margin',
      label: 'Margin',
      showsProfit: true,
      // costPrice of 0 means "not yet costed" (see the backend CostPrice field's own doc
      // comment), not "free to run" — a fake 100% margin for every un-costed test would be
      // actively misleading, so those render as "Not costed" instead of a number.
      render: (record) => {
        const price = Number(record.price ?? 0);
        // ADR-169/172: a procedure's or an injection's doctor's share is part of its cost too.
        const costPrice = Number(record.costPrice ?? 0) + Number(record.doctorCharge ?? 0);
        if (costPrice <= 0) return 'Not costed';
        const margin = price - costPrice;
        const marginPercent = price > 0 ? (margin / price) * 100 : 0;
        const sign = margin < 0 ? '-' : '';
        return `${sign}₹${Math.abs(margin).toLocaleString('en-IN')} (${marginPercent.toFixed(0)}%)`;
      },
    },
  ],
};
