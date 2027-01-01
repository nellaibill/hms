import type { Admission, DischargeSummaryReportHeader, DischargeType, Patient } from '@hms/shared';
import { bloodGroupLabel } from '@/features/patients/bloodGroupLabel';
import { doctorName, formatReportDateTime } from './reportFormat';

/** The patient's own details. They are shown and printed as the records have them, and can't be
 * changed on a summary (ADR-289). */
export type PatientDetailKey =
  | 'patientName'
  | 'uhid'
  | 'address'
  | 'ageGender'
  | 'drugAllergy'
  | 'age'
  | 'husbandName'
  | 'ipNumber'
  | 'contactNumber'
  | 'bloodGroup';

/** The admission's details, which the doctor can type over on a summary. */
type AdmissionDetailKey = keyof DischargeSummaryReportHeader;

/** The patient and admission details at the top of a department's own form, every one as text. */
export type ReportHeaderText = Record<PatientDetailKey | AdmissionDetailKey, string>;

/** Label of each detail, as the Orthopaedic form words it and in its order. */
export const REPORT_HEADER_LABELS: ReportHeaderText = {
  patientName: 'Patient Name',
  uhid: 'UHId',
  address: 'Address',
  ageGender: 'Age/Gender',
  dateOfAdmission: 'Date of Admission',
  wardBed: 'Ward/Bed',
  consultant: 'Consultant',
  dateOfDischarge: 'Date of Discharge',
  referralDoctor: 'Referral Doctor',
  dischargeStatus: 'Discharge Status',
  drugAllergy: 'Drug Allergy',
  age: 'Age',
  husbandName: 'W/O',
  ipNumber: 'IP No',
  contactNumber: 'Contact',
  bloodGroup: 'Blood Group',
};

/** The same as the Obstetrics and Gynaecology forms word them (ADR-284). */
export const OBGYN_HEADER_LABELS: ReportHeaderText = {
  ...REPORT_HEADER_LABELS,
  uhid: 'UHID',
  dateOfAdmission: 'Admission Date & Time',
  dateOfDischarge: 'Discharge Date & Time',
  drugAllergy: 'Drug Allergies',
};

const ADMISSION_DETAIL_KEYS: AdmissionDetailKey[] = [
  'dateOfAdmission',
  'wardBed',
  'consultant',
  'dateOfDischarge',
  'referralDoctor',
  'dischargeStatus',
];

const dischargeStatusLabels: Record<DischargeType, string> = {
  Normal: 'Normal',
  AgainstMedicalAdvice: 'Against Medical Advice',
  Referred: 'Referred',
};

function mapAdmissionDetails<T>(toValue: (key: AdmissionDetailKey) => T): Record<AdmissionDetailKey, T> {
  return Object.fromEntries(ADMISSION_DETAIL_KEYS.map((key) => [key, toValue(key)])) as Record<AdmissionDetailKey, T>;
}

/** What the patient's and the admission's own records say; '' for anything not on record. */
export function headerFromRecords(patient: Patient, admission: Admission, address: string): ReportHeaderText {
  const drugAllergies = patient.allergies.filter((allergy) => allergy.allergyType === 'Drug');
  // Only a woman's spouse is a "W/O".
  const husband = patient.gender === 'Female' ? patient.emergencyContacts.find((contact) => contact.relationship === 'Spouse') : undefined;
  return {
    patientName: `${patient.firstName} ${patient.lastName}`.trim(),
    uhid: patient.uhid,
    address,
    ageGender: `${patient.age} Yrs / ${patient.gender}`,
    dateOfAdmission: formatReportDateTime(admission.admissionDateTime),
    wardBed: [admission.wardName, admission.bedNumber].filter(Boolean).join(' / '),
    consultant: admission.consultantName ? doctorName(admission.consultantName) : '',
    dateOfDischarge: formatReportDateTime(admission.dischargeDateTime),
    // Only on the admission's visit, which the API reads when the draft is created.
    referralDoctor: '',
    dischargeStatus: admission.dischargeType ? dischargeStatusLabels[admission.dischargeType] : '',
    // Blank rather than "None" when there is none on record: not recorded isn't the same as not allergic.
    drugAllergy: drugAllergies.map((allergy) => allergy.specify?.trim() || 'Yes (drug not specified)').join(', '),
    age: `${patient.age} Yrs`,
    husbandName: husband?.name.trim() ?? '',
    ipNumber: admission.ipNumber ?? '',
    contactNumber: patient.primaryPhone,
    bloodGroup: patient.bloodGroup === 'Unknown' ? '' : bloodGroupLabel(patient.bloodGroup),
  };
}

/** The admission's details, with whatever the doctor typed over them on this summary. */
export function resolveAdmissionDetails(
  typed: DischargeSummaryReportHeader | null | undefined,
  records: ReportHeaderText,
): Record<AdmissionDetailKey, string> {
  return mapAdmissionDetails((key) => typed?.[key] ?? records[key]);
}

/** Everything the form prints: the patient's details as on record, the admission's as above. */
export function resolveReportHeader(typed: DischargeSummaryReportHeader | null | undefined, records: ReportHeaderText): ReportHeaderText {
  return { ...records, ...resolveAdmissionDetails(typed, records) };
}

/** The reverse of resolveAdmissionDetails: only what differs from the admission is stored, so a
 * detail nobody touched keeps following it (a discharge date entered later). */
export function toTypedHeader(
  values: DischargeSummaryReportHeader | null | undefined,
  records: ReportHeaderText,
): DischargeSummaryReportHeader {
  return mapAdmissionDetails((key) => {
    const value = values?.[key]?.trim() ?? '';
    return value === records[key].trim() ? null : value;
  });
}
