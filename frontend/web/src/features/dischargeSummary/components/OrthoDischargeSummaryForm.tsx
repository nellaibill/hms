import { ApiError, updateDischargeSummarySchema, type DischargeSummary, type DischargeSummaryFormValues } from '@hms/shared';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { get, useForm, type FieldPath } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAuth } from '@/features/auth/AuthContext';
import { toFormValues } from '../mapDischargeSummaryForm';
import { REPORT_HEADER_LABELS, resolveReportHeader, toTypedHeader, type ReportHeaderText } from '../reportHeader';
import { AiDraftPanel } from './AiDraftPanel';
import { DischargeMedicationsTable } from './DischargeMedicationsTable';
import { NumberField, TextAreaField, TextField } from './SummaryFields';

type FieldName = FieldPath<DischargeSummaryFormValues>;

/** "ReportHeader.WardBed" / "Medications[0].Route" → the form's own field name. */
function toFieldName(serverField: string): FieldName {
  return serverField
    .split('.')
    .map((part) => part.charAt(0).toLowerCase() + part.slice(1))
    .join('.') as FieldName;
}

interface OrthoDischargeSummaryFormProps {
  summary: DischargeSummary;
  /** The patient and admission details as the records have them — see useRecordsReportHeader. */
  recordsHeader: ReportHeaderText;
  isSubmitting: boolean;
  apiError: ApiError | null;
  onSave: (values: DischargeSummaryFormValues) => void;
}

/**
 * The Draft-editable Orthopaedic discharge summary (ADR-283): the hospital's printed
 * "Orthopaedic Discharge Summary" form, section by section and in its own wording, with every
 * detail in a box. The patient and admission details start as the records have them; what is typed
 * over them goes on this summary alone. Prepared By and Checked By are chosen in the Finalization
 * card below the form, as for every other department.
 */
export function OrthoDischargeSummaryForm({ summary, recordsHeader, isSubmitting, apiError, onSave }: OrthoDischargeSummaryFormProps) {
  const { hasFeature } = useAuth();
  // The records as this form was opened with them: a background refetch must not make an
  // untouched detail look edited.
  const [openedWith] = useState(recordsHeader);
  const {
    control,
    register,
    handleSubmit,
    getValues,
    setValue,
    setError,
    formState: { errors },
  } = useForm<DischargeSummaryFormValues>({
    resolver: zodResolver(updateDischargeSummarySchema),
    defaultValues: { ...toFormValues(summary), reportHeader: resolveReportHeader(summary.reportHeader, openedWith) },
  });

  useEffect(() => {
    for (const issue of apiError?.validationErrors ?? []) {
      setError(toFieldName(issue.field), { type: 'server', message: issue.message });
    }
  }, [apiError, setError]);

  const generalError = apiError && !apiError.validationErrors ? apiError.message : null;

  function field(name: FieldName) {
    return { id: name.replace('.', '-'), registration: register(name), error: get(errors, name)?.message as string | undefined };
  }

  function headerField(key: keyof ReportHeaderText) {
    return { label: REPORT_HEADER_LABELS[key], ...field(`reportHeader.${key}`) };
  }

  return (
    <form
      onSubmit={handleSubmit((values) => onSave({ ...values, reportHeader: toTypedHeader(values.reportHeader, openedWith) }))}
      noValidate
      className="flex flex-col gap-6"
    >
      {generalError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {generalError}
        </p>
      )}

      {hasFeature('discharge-summary-ai-draft') && <AiDraftPanel summaryId={summary.id} getValues={getValues} setValue={setValue} />}

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Orthopaedic Discharge Summary</CardTitle>
          <p className="text-sm text-muted-foreground">
            Filled in from the patient and admission records. Changes made here appear on this summary only.
          </p>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextField {...headerField('patientName')} />
            <TextField {...headerField('uhid')} />
            <div className="sm:row-span-3">
              <TextAreaField rows={8} {...headerField('address')} />
            </div>
            <TextField {...headerField('ageGender')} />
            <TextField {...headerField('dateOfAdmission')} />
            <TextField {...headerField('wardBed')} />
            <TextField {...headerField('consultant')} />
            <TextField {...headerField('dateOfDischarge')} />
            <TextField {...headerField('referralDoctor')} />
            <TextField {...headerField('dischargeStatus')} />
          </div>
          <TextAreaField label="Final Diagnosis" rows={3} {...field('finalDiagnosis')} />
          <TextAreaField label="Procedure(s) Done" rows={3} {...field('proceduresDone')} />
          <TextField {...headerField('drugAllergy')} />
          <TextAreaField label="Chief Complaints" rows={3} {...field('chiefComplaints')} />
          <TextAreaField label="History of Presenting Illness" rows={5} {...field('historyOfPresentingIllness')} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextAreaField label="Past Medical History" rows={2} {...field('pastMedicalHistory')} />
            <TextAreaField label="Past Surgical History" rows={2} {...field('pastSurgicalHistory')} />
            <TextAreaField label="Personal History" rows={2} {...field('personalHistory')} />
            <TextAreaField label="Developmental History (Paed)" rows={2} {...field('developmentalHistory')} />
            <TextAreaField label="Immunization History (Paed)" rows={2} {...field('immunizationHistory')} />
            <TextAreaField label="Family History" rows={2} {...field('familyHistory')} />
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Physical Examination</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField label="General Examination" rows={3} {...field('generalExamination')} />
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-4 lg:grid-cols-7">
            <NumberField label="Height (cm)" {...field('heightCm')} />
            <NumberField label="Weight (kg)" {...field('weightKg')} />
            <NumberField label="PR (/min)" step="1" {...field('pulseRate')} />
            <NumberField label="RR (/min)" step="1" {...field('respiratoryRate')} />
            <TextField label="BP (mmHg)" placeholder="e.g. 130/80" {...field('bloodPressure')} />
            <NumberField label="TEMP (°F)" {...field('temperatureF')} />
            <NumberField label="SpO2 (%)" step="1" {...field('spO2Percent')} />
          </div>
          <TextAreaField label="Head to Foot Examination (Paed)" rows={3} {...field('headToFootExamination')} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextAreaField label="CVS" rows={2} {...field('cvsFindings')} />
            <TextAreaField label="RS" rows={2} {...field('rsFindings')} />
            <TextAreaField label="P/A" rows={2} {...field('paFindings')} />
            <TextAreaField label="CNS" rows={2} {...field('cnsFindings')} />
          </div>
          <TextField label="Gait" {...field('gait')} />
          <TextAreaField label="Local Examination" rows={5} {...field('localExamination')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Surgical Details</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextField label="Primary Surgeon" {...field('primarySurgeon')} />
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="procedureDateTime">Date of Procedure</Label>
              <Input id="procedureDateTime" type="datetime-local" {...register('procedureDateTime')} />
              {errors.procedureDateTime && <p className="text-sm text-destructive">{errors.procedureDateTime.message}</p>}
            </div>
            <TextField label="Assistant Surgeon(s)" {...field('assistantSurgeons')} />
            <TextField label="Anaesthetist" {...field('anaesthetist')} />
            <TextField label="Scrub Nurse" {...field('scrubNurse')} />
            <TextField label="Anaesthesia" {...field('anaesthesia')} />
            <TextField label="Surgical Position" {...field('surgicalPosition')} />
          </div>
          <TextField label="Name of the Procedure/Surgery" {...field('procedureName')} />
          <TextAreaField label="Intra-operative Findings" rows={4} {...field('intraOperativeFindings')} />
          <TextAreaField label="Details of the Procedure/Surgery" rows={6} {...field('operativeNotes')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Course in the Hospital</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField label="Course in the Hospital" rows={7} {...field('courseInHospital')} />
          <TextAreaField label="Condition at Discharge" rows={2} {...field('conditionAtDischarge')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Medications at Discharge</CardTitle>
        </CardHeader>
        <CardContent>
          <DischargeMedicationsTable control={control} register={register} errors={errors} layout="orthopaedic" />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Disease Specific Discharge Advice</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextAreaField label="Diet" rows={2} {...field('diet')} />
            <TextAreaField label="Wound Care" rows={2} {...field('woundCare')} />
            <TextAreaField label="Ambulation/Resumption of Activities" rows={3} {...field('activity')} />
            <TextAreaField label="Physiotherapy" rows={3} {...field('physiotherapy')} />
          </div>
          <TextAreaField label="Review" rows={2} {...field('reviewInstructions')} />
          <TextAreaField
            label="Emergency Care/Review – Call the Hospital / Come to the Casualty immediately if the patient has any one of the following signs/symptoms"
            rows={3}
            {...field('emergencyInstructions')}
          />
        </CardContent>
      </Card>

      <div className="flex gap-3">
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Saving…' : 'Save'}
        </Button>
      </div>
    </form>
  );
}
