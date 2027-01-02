import type { DischargeSummaryDraftSuggestion, DischargeSummaryFormValues } from '@hms/shared';
import type { FieldPath } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAuth } from '@/features/auth/AuthContext';
import { useDepartmentSummaryForm, type DepartmentSummaryFormProps } from '../hooks/useDepartmentSummaryForm';
import { EMERGENCY_REVIEW_PROMPT, TEMPLATE_TEXTS, withTemplateText, type ObGynTemplate } from '../obgynTemplateText';
import { withBlankDeliveryRows } from '../previousDeliveries';
import { OBGYN_HEADER_LABELS } from '../reportHeader';
import { AiDraftPanel, type DraftEntry } from './AiDraftPanel';
import { DischargeMedicationsTable } from './DischargeMedicationsTable';
import { PreviousDeliveriesTable } from './PreviousDeliveriesTable';
import { NumberField, ReadOnlyField, TextAreaField, TextField } from './SummaryFields';

type FieldName = FieldPath<DischargeSummaryFormValues>;

const filledLines = (...values: (string | null | undefined)[]) => values.filter((value) => value?.trim()).join('\n');

/** These forms have one history box and one advice box where the AI drafts several. Its vitals are
 * left out: they are the latest reading, and Clinical Examination is the patient as admitted. */
function toObGynEntries(suggestion: DischargeSummaryDraftSuggestion): DraftEntry[] {
  return [
    ['historyOfPresentingIllness', filledLines(suggestion.chiefComplaints, suggestion.historyOfPresentingIllness)],
    ['courseInHospital', suggestion.courseInHospital],
    ['conditionAtDischarge', suggestion.conditionAtDischarge],
    [
      'obstetricsGynaecology.dischargeAdvice',
      filledLines(suggestion.activity, suggestion.diet?.trim() && `Diet – ${suggestion.diet.trim()}`, suggestion.woundCare, suggestion.physiotherapy),
    ],
    ['reviewInstructions', suggestion.reviewInstructions],
    ['emergencyInstructions', suggestion.emergencyInstructions],
  ];
}

interface ObGynDischargeSummaryFormProps extends DepartmentSummaryFormProps {
  template: ObGynTemplate;
}

/**
 * The Draft-editable Obstetrics and Gynaecology discharge summaries (ADR-284): the hospital's two
 * printed forms, section by section and in their own wording. The two are alike but for a few
 * boxes, so changing `template` keeps everything already typed. The forms' ready-made wording is
 * a button beside its box (see obgynTemplateText.ts). Prepared By and Verified By are chosen in the
 * Finalization card below the form, as for every other department.
 */
export function ObGynDischargeSummaryForm({ template, ...props }: ObGynDischargeSummaryFormProps) {
  const { summary, recordsHeader, isSubmitting } = props;
  const isObstetrics = template === 'Obstetrics';
  const { hasFeature } = useAuth();
  const { form, field, headerField, patientField, onSubmit, generalError } = useDepartmentSummaryForm(props, OBGYN_HEADER_LABELS, (values) => ({
    ...values,
    obstetricsGynaecology: values.obstetricsGynaecology && {
      ...values.obstetricsGynaecology,
      previousDeliveries: withBlankDeliveryRows(values.obstetricsGynaecology.previousDeliveries),
    },
  }));
  const {
    control,
    register,
    getValues,
    setValue,
    formState: { errors },
  } = form;

  /** A labelled box, with the form's ready-made wording for it on buttons beside the label. */
  function box(label: string, name: FieldName) {
    const texts = TEMPLATE_TEXTS[template][name];
    return {
      label,
      ...field(name),
      actions: texts?.map((wording) => (
        <Button
          key={wording.label}
          type="button"
          variant="outline"
          size="sm"
          className="h-6 px-2 text-xs font-normal"
          title="Adds the form's ready-made wording. Change it to fit the patient and fill in the ____ blanks."
          aria-label={`Add "${wording.label}" to ${label}`}
          onClick={() =>
            setValue(name, withTemplateText(String(getValues(name) ?? ''), wording, recordsHeader.age), {
              shouldDirty: true,
              shouldValidate: true,
            })
          }
        >
          + {wording.label}
        </Button>
      )),
    };
  }

  return (
    <form onSubmit={onSubmit} noValidate className="flex flex-col gap-6">
      {generalError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {generalError}
        </p>
      )}

      {summary.status === 'Draft' && hasFeature('discharge-summary-ai-draft') && (
        <AiDraftPanel summaryId={summary.id} getValues={getValues} setValue={setValue} toEntries={toObGynEntries} />
      )}

      <Card>
        <CardHeader>
          <CardTitle className="text-base">{template} Discharge Summary</CardTitle>
          <p className="text-sm text-muted-foreground">
            Filled in from the patient and admission records. The shaded patient details are corrected in the patient&apos;s record. Other
            changes made here appear on this summary only.
          </p>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <ReadOnlyField {...patientField('patientName')} />
            <ReadOnlyField {...patientField('age')} />
            <ReadOnlyField {...patientField('husbandName')} />
            <ReadOnlyField {...patientField('uhid')} />
            <ReadOnlyField {...patientField('ipNumber')} />
            <ReadOnlyField {...patientField('contactNumber')} />
          </div>
          <ReadOnlyField rows={2} {...patientField('address')} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <TextField {...headerField('dateOfAdmission')} />
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="procedureDateTime">Date of Procedure</Label>
              <Input id="procedureDateTime" type="datetime-local" {...register('procedureDateTime')} />
              {errors.procedureDateTime && <p className="text-sm text-destructive">{errors.procedureDateTime.message}</p>}
            </div>
            <TextField {...headerField('dateOfDischarge')} />
            <TextField {...headerField('consultant')} />
          </div>
          <TextAreaField rows={3} {...box('Diagnosis', 'finalDiagnosis')} />
          <TextAreaField rows={2} {...box('Procedure Done', 'proceduresDone')} />
          <TextAreaField rows={2} {...box('Indication', 'obstetricsGynaecology.indication')} />
          <ReadOnlyField {...patientField('drugAllergy')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">History</CardTitle>
          <p className="text-sm text-muted-foreground">
            The + buttons add the form&apos;s ready-made wording. Change it to fit the patient and fill in the ____ blanks.
          </p>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField rows={5} {...box(isObstetrics ? 'History' : 'Presenting Illness', 'historyOfPresentingIllness')} />
          {isObstetrics && <TextAreaField rows={9} {...box('Antenatal History', 'obstetricsGynaecology.antenatalHistory')} />}
          <TextAreaField rows={3} {...box('Medicine on Admission', 'obstetricsGynaecology.medicineOnAdmission')} />
          <TextAreaField rows={3} {...box('Past History', 'pastMedicalHistory')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Personal History</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextField {...box('Menstrual History', 'obstetricsGynaecology.menstrualCycles')} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            {!isObstetrics && (
              <>
                <TextField {...box('HMB', 'obstetricsGynaecology.hmb')} />
                <TextField {...box('Dysmenorrhoea', 'obstetricsGynaecology.dysmenorrhoea')} />
              </>
            )}
            <TextField {...box('LMP', 'obstetricsGynaecology.lmp')} />
            {isObstetrics ? <TextField {...box('EDC', 'obstetricsGynaecology.edc')} /> : <TextField {...box('PMP', 'obstetricsGynaecology.pmp')} />}
          </div>
          <TextAreaField rows={2} {...box('Marital History', 'obstetricsGynaecology.maritalHistory')} />
          {isObstetrics ? (
            <>
              <TextField {...box('Obstetric History – Parity Index', 'obstetricsGynaecology.obstetricHistory')} />
              <PreviousDeliveriesTable control={control} register={register} errors={errors} />
            </>
          ) : (
            <TextAreaField rows={2} {...box('Obstetric History', 'obstetricsGynaecology.obstetricHistory')} />
          )}
          <TextAreaField rows={2} {...box('Family History', 'familyHistory')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Clinical Examination</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField rows={3} {...box('General Examination', 'generalExamination')} />
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
            <TextField placeholder="e.g. 130/80" {...box('BP (mmHg)', 'bloodPressure')} />
            <NumberField step="1" {...box('PR (/min)', 'pulseRate')} />
          </div>
          <TextAreaField rows={isObstetrics ? 6 : 3} {...box('P/A', 'paFindings')} />
          {!isObstetrics && <TextAreaField rows={3} {...box('P/S', 'obstetricsGynaecology.psFindings')} />}
          <TextAreaField rows={3} {...box('P/V', 'obstetricsGynaecology.pvFindings')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Investigations</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-4">
            <ReadOnlyField {...patientField('bloodGroup')} />
          </div>
          <TextAreaField rows={3} {...box('Investigations', 'obstetricsGynaecology.investigations')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Course in the Hospital and Discussion</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField rows={9} {...box('Course in the Hospital', 'courseInHospital')} />
          <TextAreaField rows={6} {...box('Treatment Given', 'obstetricsGynaecology.treatmentGiven')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Operative Notes</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          {/* The Obstetrics form can hold more than one procedure, so each is headed in the notes. */}
          {!isObstetrics && <TextField {...box('Name of the Procedure Done', 'procedureName')} />}
          <TextAreaField rows={12} {...box(isObstetrics ? 'Procedure Done' : 'Details of the Procedure', 'operativeNotes')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Condition at Discharge</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField rows={4} {...box('Condition at Discharge', 'conditionAtDischarge')} />
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
            <TextField {...box('Hb (g/dL)', 'obstetricsGynaecology.hbAtDischarge')} />
            <TextField placeholder="e.g. 130/80" {...box('BP (mmHg)', 'obstetricsGynaecology.bpAtDischarge')} />
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Discharge Advice</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <TextAreaField rows={isObstetrics ? 10 : 5} {...box('Discharge Advice', 'obstetricsGynaecology.dischargeAdvice')} />
          <TextAreaField rows={2} {...box('Follow-up', 'reviewInstructions')} />
          <TextAreaField rows={5} {...box(`Emergency Review – ${EMERGENCY_REVIEW_PROMPT.replace(/:$/, '')}`, 'emergencyInstructions')} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Discharge Medications</CardTitle>
        </CardHeader>
        <CardContent>
          <DischargeMedicationsTable control={control} register={register} errors={errors} layout="obgyn" />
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
