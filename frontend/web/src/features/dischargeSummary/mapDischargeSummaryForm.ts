import type {
  DischargeSummary,
  DischargeSummaryFormValues,
  DischargeSummaryTemplate,
  ObstetricsGynaecologyDetails,
  UpdateDischargeSummaryRequest,
} from '@hms/shared';
import { fromHospitalDateTimeInput, toHospitalDateTimeInput } from '@/lib/hospitalTime';

function toStringValue(value: string | null | undefined): string {
  return value ?? '';
}

function toOptionalNumber(value: number | null | undefined): number | undefined {
  return value === null || value === undefined ? undefined : value;
}

/** "YYYY-MM-DDTHH:mm" for an <input type="datetime-local"> value, in India's time (ADR-147). */
function toDateTimeLocalValue(iso: string): string {
  return toHospitalDateTimeInput(iso);
}

type ObstetricsGynaecologyValues = NonNullable<DischargeSummaryFormValues['obstetricsGynaecology']>;

function toObstetricsGynaecologyValues(details: ObstetricsGynaecologyDetails): ObstetricsGynaecologyValues {
  return {
    indication: toStringValue(details.indication),
    antenatalHistory: toStringValue(details.antenatalHistory),
    medicineOnAdmission: toStringValue(details.medicineOnAdmission),
    menstrualCycles: toStringValue(details.menstrualCycles),
    hmb: toStringValue(details.hmb),
    dysmenorrhoea: toStringValue(details.dysmenorrhoea),
    lmp: toStringValue(details.lmp),
    pmp: toStringValue(details.pmp),
    edc: toStringValue(details.edc),
    maritalHistory: toStringValue(details.maritalHistory),
    obstetricHistory: toStringValue(details.obstetricHistory),
    previousDeliveries: details.previousDeliveries.map((delivery) => ({
      year: toStringValue(delivery.year),
      gestationalAge: toStringValue(delivery.gestationalAge),
      modeOfDelivery: toStringValue(delivery.modeOfDelivery),
      indication: toStringValue(delivery.indication),
      babyDetails: toStringValue(delivery.babyDetails),
    })),
    psFindings: toStringValue(details.psFindings),
    pvFindings: toStringValue(details.pvFindings),
    investigations: toStringValue(details.investigations),
    treatmentGiven: toStringValue(details.treatmentGiven),
    hbAtDischarge: toStringValue(details.hbAtDischarge),
    bpAtDischarge: toStringValue(details.bpAtDischarge),
    dischargeAdvice: toStringValue(details.dischargeAdvice),
  };
}

/** Seeds the edit form from a freshly-loaded DischargeSummary — null/undefined API values
 * become '' (strings) or undefined (numbers) so react-hook-form's controlled inputs never
 * flip from uncontrolled to controlled. */
export function toFormValues(summary: DischargeSummary): DischargeSummaryFormValues {
  return {
    // Kept as stored (null = follow the records) so the standard form, which doesn't show these,
    // saves them back unchanged. The departments' own forms show them filled in — see reportHeader.ts.
    reportHeader: summary.reportHeader,

    finalDiagnosis: toStringValue(summary.finalDiagnosis),
    proceduresDone: toStringValue(summary.proceduresDone),

    chiefComplaints: toStringValue(summary.chiefComplaints),
    historyOfPresentingIllness: toStringValue(summary.historyOfPresentingIllness),
    pastMedicalHistory: toStringValue(summary.pastMedicalHistory),
    pastSurgicalHistory: toStringValue(summary.pastSurgicalHistory),
    familyHistory: toStringValue(summary.familyHistory),
    personalHistory: toStringValue(summary.personalHistory),
    developmentalHistory: toStringValue(summary.developmentalHistory),
    immunizationHistory: toStringValue(summary.immunizationHistory),

    generalExamination: toStringValue(summary.generalExamination),
    headToFootExamination: toStringValue(summary.headToFootExamination),
    cvsFindings: toStringValue(summary.cvsFindings),
    rsFindings: toStringValue(summary.rsFindings),
    paFindings: toStringValue(summary.paFindings),
    cnsFindings: toStringValue(summary.cnsFindings),
    localExamination: toStringValue(summary.localExamination),
    gait: toStringValue(summary.gait),

    heightCm: toOptionalNumber(summary.heightCm),
    weightKg: toOptionalNumber(summary.weightKg),
    pulseRate: toOptionalNumber(summary.pulseRate),
    respiratoryRate: toOptionalNumber(summary.respiratoryRate),
    temperatureF: toOptionalNumber(summary.temperatureF),
    spO2Percent: toOptionalNumber(summary.spO2Percent),
    bloodPressure: toStringValue(summary.bloodPressure),

    courseInHospital: toStringValue(summary.courseInHospital),

    procedureName: toStringValue(summary.procedureName),
    procedureDateTime: summary.procedureDateTime ? toDateTimeLocalValue(summary.procedureDateTime) : '',
    primarySurgeon: toStringValue(summary.primarySurgeon),
    assistantSurgeons: toStringValue(summary.assistantSurgeons),
    anaesthetist: toStringValue(summary.anaesthetist),
    anaesthesia: toStringValue(summary.anaesthesia),
    scrubNurse: toStringValue(summary.scrubNurse),
    surgicalPosition: toStringValue(summary.surgicalPosition),
    intraOperativeFindings: toStringValue(summary.intraOperativeFindings),
    operativeNotes: toStringValue(summary.operativeNotes),

    diet: toStringValue(summary.diet),
    woundCare: toStringValue(summary.woundCare),
    activity: toStringValue(summary.activity),
    physiotherapy: toStringValue(summary.physiotherapy),
    reviewInstructions: toStringValue(summary.reviewInstructions),
    emergencyInstructions: toStringValue(summary.emergencyInstructions),
    conditionAtDischarge: toStringValue(summary.conditionAtDischarge),

    obstetricsGynaecology: toObstetricsGynaecologyValues(summary.obstetricsGynaecology),

    medications: summary.medications.map((medication) => ({
      sortOrder: medication.sortOrder,
      drugName: medication.drugName,
      dose: medication.dose,
      route: medication.route,
      morningQty: medication.morningQty,
      noonQty: medication.noonQty,
      eveningQty: medication.eveningQty,
      nightQty: medication.nightQty,
      durationDays: medication.durationDays,
      foodInstruction: medication.foodInstruction,
      frequency: toStringValue(medication.frequency),
      quantity: toStringValue(medication.quantity),
    })),
  };
}

/** Converts the parsed (post-zod) form values back into the PUT request shape — '' becomes
 * null for optional strings, matching what UpdateDischargeSummaryRequest expects. Pass the chosen
 * form where the department leaves a choice (ADR-284). */
export function toUpdateRequest(values: DischargeSummaryFormValues, chosenTemplate: DischargeSummaryTemplate | null = null): UpdateDischargeSummaryRequest {
  const orNull = (value: string | undefined) => (value ? value : null);

  return {
    template: chosenTemplate,

    // Not through orNull: '' is a detail the doctor cleared, null one that follows the records.
    reportHeader: values.reportHeader ?? null,

    finalDiagnosis: orNull(values.finalDiagnosis),
    proceduresDone: orNull(values.proceduresDone),

    chiefComplaints: orNull(values.chiefComplaints),
    historyOfPresentingIllness: orNull(values.historyOfPresentingIllness),
    pastMedicalHistory: orNull(values.pastMedicalHistory),
    pastSurgicalHistory: orNull(values.pastSurgicalHistory),
    familyHistory: orNull(values.familyHistory),
    personalHistory: orNull(values.personalHistory),
    developmentalHistory: orNull(values.developmentalHistory),
    immunizationHistory: orNull(values.immunizationHistory),

    generalExamination: orNull(values.generalExamination),
    headToFootExamination: orNull(values.headToFootExamination),
    cvsFindings: orNull(values.cvsFindings),
    rsFindings: orNull(values.rsFindings),
    paFindings: orNull(values.paFindings),
    cnsFindings: orNull(values.cnsFindings),
    localExamination: orNull(values.localExamination),
    gait: orNull(values.gait),

    heightCm: values.heightCm ?? null,
    weightKg: values.weightKg ?? null,
    pulseRate: values.pulseRate ?? null,
    respiratoryRate: values.respiratoryRate ?? null,
    temperatureF: values.temperatureF ?? null,
    spO2Percent: values.spO2Percent ?? null,
    bloodPressure: orNull(values.bloodPressure),

    courseInHospital: orNull(values.courseInHospital),

    procedureName: orNull(values.procedureName),
    procedureDateTime: values.procedureDateTime ? fromHospitalDateTimeInput(values.procedureDateTime) : null,
    primarySurgeon: orNull(values.primarySurgeon),
    assistantSurgeons: orNull(values.assistantSurgeons),
    anaesthetist: orNull(values.anaesthetist),
    anaesthesia: orNull(values.anaesthesia),
    scrubNurse: orNull(values.scrubNurse),
    surgicalPosition: orNull(values.surgicalPosition),
    intraOperativeFindings: orNull(values.intraOperativeFindings),
    operativeNotes: orNull(values.operativeNotes),

    diet: orNull(values.diet),
    woundCare: orNull(values.woundCare),
    activity: orNull(values.activity),
    physiotherapy: orNull(values.physiotherapy),
    reviewInstructions: orNull(values.reviewInstructions),
    emergencyInstructions: orNull(values.emergencyInstructions),
    conditionAtDischarge: orNull(values.conditionAtDischarge),

    // Blank text and empty delivery rows are dropped by the API.
    obstetricsGynaecology: values.obstetricsGynaecology ?? null,

    medications: values.medications.map((medication) => ({
      ...medication,
      frequency: orNull(medication.frequency),
      quantity: orNull(medication.quantity),
    })),
  };
}
