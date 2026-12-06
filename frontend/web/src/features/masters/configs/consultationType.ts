import { Stethoscope } from 'lucide-react';
import { CONSULTATION_TOKEN_QUEUES } from '@hms/shared';
import type { MasterEntityConfig } from '../engine/types';

export const consultationTypeConfig: MasterEntityConfig = {
  key: 'consultationType',
  label: 'Consultation Type',
  labelPlural: 'Consultation Types',
  description: "Doctor consultation categories and their standard fees (e.g. In-house Regular, Priority, Emergency) — shared reference data for Patient registration.",
  icon: Stethoscope,
  section: 'Hospital Reference Data',
  nameField: 'name',
  fields: [
    { key: 'name', label: 'Consultation Type Name', type: 'text', required: true },
    {
      key: 'shortName',
      label: 'Short Name',
      type: 'text',
      placeholder: 'e.g. Regular',
      // ADR-127: reports (OP Report, Collection Summary…) show this instead of the full name.
      helpText: 'Shown in reports instead of the full name, e.g. Regular, Priority, Emergency. Bills keep the full name. Up to 40 characters.',
    },
    {
      key: 'amount',
      label: 'Hospital Charge (₹)',
      type: 'decimal',
      min: 0,
      step: 1,
      // Not shown as a list column anymore — the per-consultant Consultant Charge/Hospital
      // Charge/Hospital Income breakdown now lives on the Consultant Edit page (see
      // configs/consultant.ts's 'reference-checkboxes-amount' field), which made this list's
      // own Amount/Running Cost/Margin columns redundant. Still editable on this entity's own
      // Add/Edit form — that's what the Consultant page's read-only Hospital Charge reads from.
      showInTable: false,
      helpText: 'What the patient is billed for this consultation type. Leave blank for categories with no fixed rate (e.g. On-call) — decided per visit instead.',
    },
    {
      key: 'tokenQueue',
      label: 'Token Queue',
      type: 'select',
      // ADR-199: each consultant numbers Regular and Priority patients separately every day.
      options: CONSULTATION_TOKEN_QUEUES.map((queue) => ({ value: queue, label: queue })),
      defaultValue: 'Regular',
      required: true,
      helpText: 'Which token a patient billed this type gets: Regular (R-1, R-2…) or Priority (P-1, P-2…). Each doctor counts both from 1 every day. Emergency and On-call go in Regular unless you change them.',
    },
  ],
};
