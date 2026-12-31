import type { DischargeSummaryStatus, DischargeSummaryTemplate, FoodInstruction } from '../../enums';

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeMedicationRequest — one discharge
 * medication line, as submitted on Update. The full list is replaced wholesale each time
 * (list-sync, no separate per-line CRUD endpoints).
 */
export interface DischargeMedicationRequest {
  sortOrder: number;
  drugName: string;
  dose: string;
  route: string;
  morningQty: number;
  noonQty: number;
  eveningQty: number;
  nightQty: number;
  durationDays: number;
  foodInstruction: FoodInstruction;
  /** "TDS", "SOS"… — not on the standard form (ADR-283). */
  frequency?: string | null;
  /** How much to give in all, "10 tabs" — only on the Obstetrics and Gynaecology forms (ADR-284). */
  quantity?: string | null;
}

/** Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeMedicationResponse (Id added, same other fields). */
export interface DischargeMedicationResponse extends DischargeMedicationRequest {
  id: string;
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeSummaryReportHeader — the patient and
 * admission details printed at the top of a department's own form (ADR-283). Null or undefined means
 * "print what the records say"; a value, even '', is what the doctor typed over it on this
 * summary. The records themselves are never changed.
 */
export interface DischargeSummaryReportHeader {
  patientName?: string | null;
  uhid?: string | null;
  address?: string | null;
  ageGender?: string | null;
  dateOfAdmission?: string | null;
  wardBed?: string | null;
  consultant?: string | null;
  dateOfDischarge?: string | null;
  /** Filled at Create time from the admission's visit when a doctor referred the patient. */
  referralDoctor?: string | null;
  dischargeStatus?: string | null;
  drugAllergy?: string | null;

  // Only on the Obstetrics and Gynaecology forms (ADR-284).
  age?: string | null;
  /** The form's "W/O". */
  husbandName?: string | null;
  ipNumber?: string | null;
  contactNumber?: string | null;
  bloodGroup?: string | null;
}

/** Mirrors HMS.Modules.DischargeSummary.Contracts.PreviousDelivery — one row of the Obstetrics form's table. */
export interface PreviousDelivery {
  year?: string | null;
  gestationalAge?: string | null;
  modeOfDelivery?: string | null;
  indication?: string | null;
  babyDetails?: string | null;
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.ObstetricsGynaecologyDetails — what only the
 * Obstetrics and Gynaecology forms ask for (ADR-284). The two share it, so a summary moved from
 * one form to the other keeps what was typed; each form shows and prints its own part.
 */
export interface ObstetricsGynaecologyDetails {
  indication?: string | null;
  /** Obstetrics only. */
  antenatalHistory?: string | null;
  medicineOnAdmission?: string | null;
  menstrualCycles?: string | null;
  /** Heavy menstrual bleeding. Gynaecology only. */
  hmb?: string | null;
  /** Gynaecology only. */
  dysmenorrhoea?: string | null;
  lmp?: string | null;
  /** Previous menstrual period. Gynaecology only. */
  pmp?: string | null;
  /** Expected date of confinement. Obstetrics only. */
  edc?: string | null;
  maritalHistory?: string | null;
  /** The parity index on the Obstetrics form, the whole history on the Gynaecology one. */
  obstetricHistory?: string | null;
  /** Obstetrics only. */
  previousDeliveries: PreviousDelivery[];
  /** Per speculum. Gynaecology only. */
  psFindings?: string | null;
  /** Per vaginum. */
  pvFindings?: string | null;
  investigations?: string | null;
  treatmentGiven?: string | null;
  hbAtDischarge?: string | null;
  bpAtDischarge?: string | null;
  dischargeAdvice?: string | null;
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.UpdateDischargeSummaryRequest — every
 * clinical/examination/vitals/course/surgical/advice field, submitted together on every PUT
 * (no per-field PATCH). Only allowed while Status is Draft; rejected once Finalized.
 */
export interface UpdateDischargeSummaryRequest {
  /** The form chosen for this summary, where templateChoices offers more than one. */
  template?: DischargeSummaryTemplate | null;

  /** What was typed over the printed patient/admission details; null for none. */
  reportHeader?: DischargeSummaryReportHeader | null;

  /** Independently editable from its Create-time prefill (Admission.FinalDiagnosis). */
  finalDiagnosis?: string | null;
  /** The Orthopaedic form's "Procedure(s) Done" line — separate from procedureName. */
  proceduresDone?: string | null;

  // Clinical.
  chiefComplaints?: string | null;
  historyOfPresentingIllness?: string | null;
  pastMedicalHistory?: string | null;
  pastSurgicalHistory?: string | null;
  familyHistory?: string | null;
  personalHistory?: string | null;
  developmentalHistory?: string | null;
  immunizationHistory?: string | null;

  // Examination.
  generalExamination?: string | null;
  headToFootExamination?: string | null;
  cvsFindings?: string | null;
  rsFindings?: string | null;
  paFindings?: string | null;
  cnsFindings?: string | null;
  localExamination?: string | null;
  gait?: string | null;

  // Vitals — a single snapshot, not a repeating observations table.
  heightCm?: number | null;
  weightKg?: number | null;
  pulseRate?: number | null;
  respiratoryRate?: number | null;
  temperatureF?: number | null;
  spO2Percent?: number | null;
  /** Free-text, e.g. "130/80". */
  bloodPressure?: string | null;

  courseInHospital?: string | null;

  // Surgical Details — plain manual fields (no OT module yet).
  procedureName?: string | null;
  procedureDateTime?: string | null;
  primarySurgeon?: string | null;
  assistantSurgeons?: string | null;
  anaesthetist?: string | null;
  anaesthesia?: string | null;
  scrubNurse?: string | null;
  surgicalPosition?: string | null;
  intraOperativeFindings?: string | null;
  operativeNotes?: string | null;

  // Discharge Advice.
  diet?: string | null;
  woundCare?: string | null;
  activity?: string | null;
  physiotherapy?: string | null;
  reviewInstructions?: string | null;
  emergencyInstructions?: string | null;
  conditionAtDischarge?: string | null;

  /** What only the Obstetrics and Gynaecology forms ask for. */
  obstetricsGynaecology?: ObstetricsGynaecologyDetails | null;

  /** The full medication list — replaces whatever was there before in one call. An empty
   * list clears every medication line. */
  medications: DischargeMedicationRequest[];
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.FinalizeDischargeSummaryRequest — sign-off
 * captured once, at Finalize, not a multi-step approval workflow. All three fields are
 * optional: a hospital that only ever fills in "Prepared By" still gets a valid, finalized
 * summary.
 */
export interface FinalizeDischargeSummaryRequest {
  preparedByUserId?: string | null;
  checkedByUserId?: string | null;
  consultantApprovedByUserId?: string | null;
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeSummaryResponse — deliberately
 * carries only this aggregate's own authored content, no live-joined Patient/Admission
 * display fields (name, UHID, ward/bed, consultant, etc.). Per the approved plan, those are
 * fetched separately from GET /api/v1/patients/{id} and GET /api/v1/ipd/admissions/{id} at
 * render time, never duplicated here.
 */
export interface DischargeSummary {
  id: string;
  admissionId: string;
  patientId: string;
  status: DischargeSummaryStatus;
  /** Whether it isn't locked for the signed-in user (ADR-285): a draft, or finalized today, or on
   * any day for an Admin or Super Admin. */
  canEdit: boolean;
  /** The form this summary is filled in and printed on. */
  template: DischargeSummaryTemplate;
  /** The forms to choose from when the department covers both Obstetrics and Gynaecology (ADR-284),
   * else empty. template stays 'Standard' until one is chosen. */
  templateChoices: DischargeSummaryTemplate[];
  reportHeader: DischargeSummaryReportHeader;

  /** Pre-filled from Admission.FinalDiagnosis at Create time, independently editable from that point. */
  finalDiagnosis?: string | null;
  /** The Orthopaedic form's "Procedure(s) Done" line — separate from procedureName. */
  proceduresDone?: string | null;

  // Clinical.
  chiefComplaints?: string | null;
  historyOfPresentingIllness?: string | null;
  pastMedicalHistory?: string | null;
  pastSurgicalHistory?: string | null;
  familyHistory?: string | null;
  personalHistory?: string | null;
  developmentalHistory?: string | null;
  immunizationHistory?: string | null;

  // Examination.
  generalExamination?: string | null;
  headToFootExamination?: string | null;
  cvsFindings?: string | null;
  rsFindings?: string | null;
  paFindings?: string | null;
  cnsFindings?: string | null;
  localExamination?: string | null;
  gait?: string | null;

  // Vitals.
  heightCm?: number | null;
  weightKg?: number | null;
  pulseRate?: number | null;
  respiratoryRate?: number | null;
  temperatureF?: number | null;
  spO2Percent?: number | null;
  bloodPressure?: string | null;

  courseInHospital?: string | null;

  // Surgical Details.
  procedureName?: string | null;
  procedureDateTime?: string | null;
  primarySurgeon?: string | null;
  assistantSurgeons?: string | null;
  anaesthetist?: string | null;
  anaesthesia?: string | null;
  scrubNurse?: string | null;
  surgicalPosition?: string | null;
  intraOperativeFindings?: string | null;
  operativeNotes?: string | null;

  // Discharge Advice.
  diet?: string | null;
  woundCare?: string | null;
  activity?: string | null;
  physiotherapy?: string | null;
  reviewInstructions?: string | null;
  emergencyInstructions?: string | null;
  conditionAtDischarge?: string | null;

  obstetricsGynaecology: ObstetricsGynaecologyDetails;

  medications: DischargeMedicationResponse[];

  preparedByUserId?: string | null;
  checkedByUserId?: string | null;
  consultantApprovedByUserId?: string | null;
  finalizedAt?: string | null;
  finalizedByUserId?: string | null;

  createdAt: string;
  updatedAt?: string | null;
}

/**
 * Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeSummaryDraftSuggestion — AI-drafted
 * narrative fields plus vitals copied from the last IPD reading. A suggestion only: the form
 * merges it into its own state and still saves through update; nothing is persisted by the call
 * that returns it. Discharge medications are deliberately absent.
 */
export interface DischargeSummaryDraftSuggestion {
  chiefComplaints?: string | null;
  historyOfPresentingIllness?: string | null;
  courseInHospital?: string | null;
  conditionAtDischarge?: string | null;
  diet?: string | null;
  woundCare?: string | null;
  activity?: string | null;
  physiotherapy?: string | null;
  reviewInstructions?: string | null;
  emergencyInstructions?: string | null;

  heightCm?: number | null;
  weightKg?: number | null;
  pulseRate?: number | null;
  respiratoryRate?: number | null;
  temperatureF?: number | null;
  spO2Percent?: number | null;
  bloodPressure?: string | null;
}
