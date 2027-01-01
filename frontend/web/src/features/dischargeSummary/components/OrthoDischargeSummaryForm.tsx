import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAuth } from '@/features/auth/AuthContext';
import { useDepartmentSummaryForm, type DepartmentSummaryFormProps } from '../hooks/useDepartmentSummaryForm';
import { REPORT_HEADER_LABELS } from '../reportHeader';
import { AiDraftPanel } from './AiDraftPanel';
import { DischargeMedicationsTable } from './DischargeMedicationsTable';
import { NumberField, ReadOnlyField, TextAreaField, TextField } from './SummaryFields';

/**
 * The Draft-editable Orthopaedic discharge summary (ADR-283): the hospital's printed
 * "Orthopaedic Discharge Summary" form, section by section and in its own wording, with every
 * detail in a box. The patient's details are read-only (ADR-289). The admission's start as the
 * record has them, and what is typed over them goes on this summary alone. Prepared By and Checked
 * By are chosen in the Finalization card below the form, as for every other department.
 */
export function OrthoDischargeSummaryForm(props: DepartmentSummaryFormProps) {
  const { summary, isSubmitting } = props;
  const { hasFeature } = useAuth();
  const { form, field, headerField, patientField, onSubmit, generalError } = useDepartmentSummaryForm(props, REPORT_HEADER_LABELS);
  const {
    control,
    register,
    getValues,
    setValue,
    formState: { errors },
  } = form;

  return (
    <form onSubmit={onSubmit} noValidate className="flex flex-col gap-6">
      {generalError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {generalError}
        </p>
      )}

      {summary.status === 'Draft' && hasFeature('discharge-summary-ai-draft') && (
        <AiDraftPanel summaryId={summary.id} getValues={getValues} setValue={setValue} />
      )}

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Orthopaedic Discharge Summary</CardTitle>
          <p className="text-sm text-muted-foreground">
            Filled in from the patient and admission records. The shaded patient details are corrected in the patient&apos;s record. Other
            changes made here appear on this summary only.
          </p>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <ReadOnlyField {...patientField('patientName')} />
            <ReadOnlyField {...patientField('uhid')} />
            <div className="sm:row-span-3">
              <ReadOnlyField rows={8} {...patientField('address')} />
            </div>
            <ReadOnlyField {...patientField('ageGender')} />
            <TextField {...headerField('dateOfAdmission')} />
            <TextField {...headerField('wardBed')} />
            <TextField {...headerField('consultant')} />
            <TextField {...headerField('dateOfDischarge')} />
            <TextField {...headerField('referralDoctor')} />
            <TextField {...headerField('dischargeStatus')} />
          </div>
          <TextAreaField label="Final Diagnosis" rows={3} {...field('finalDiagnosis')} />
          <TextAreaField label="Procedure(s) Done" rows={3} {...field('proceduresDone')} />
          <ReadOnlyField {...patientField('drugAllergy')} />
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
