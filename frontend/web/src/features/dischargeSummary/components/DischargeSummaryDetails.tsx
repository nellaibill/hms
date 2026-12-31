import type { DischargeSummary, StaffDirectoryEntry } from '@hms/shared';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { isObGynTemplate } from '../obgynTemplateText';
import { ObGynSummaryDetails } from './ObGynSummaryDetails';
import { SummaryDetail } from './SummaryDetail';

const foodInstructionLabels: Record<string, string> = {
  BeforeFood: 'Before food',
  AfterFood: 'After food',
};

function staffName(id: string | null | undefined, staff: StaffDirectoryEntry[]): string {
  if (!id) return '—';
  const entry = staff.find((s) => s.id === id);
  return entry ? `${entry.firstName} ${entry.lastName}` : '—';
}

/** The standard and Orthopaedic forms' sections down to the medications. */
function ClinicalDetails({ summary, isOrthopaedic }: { summary: DischargeSummary; isOrthopaedic: boolean }) {
  return (
    <>
      <Card>
        <CardHeader>
          <CardTitle className="text-base">Diagnosis &amp; Clinical Summary</CardTitle>
        </CardHeader>
        <CardContent className="grid grid-cols-1 gap-4">
          <SummaryDetail label="Final diagnosis" value={summary.finalDiagnosis} />
          {isOrthopaedic && <SummaryDetail label="Procedure(s) done" value={summary.proceduresDone} />}
          <SummaryDetail label="Chief complaints" value={summary.chiefComplaints} />
          <SummaryDetail label="History of presenting illness" value={summary.historyOfPresentingIllness} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Past medical history" value={summary.pastMedicalHistory} />
            <SummaryDetail label="Past surgical history" value={summary.pastSurgicalHistory} />
            <SummaryDetail label="Family history" value={summary.familyHistory} />
            <SummaryDetail label="Personal history" value={summary.personalHistory} />
            {isOrthopaedic && (
              <>
                <SummaryDetail label="Developmental history (Paed)" value={summary.developmentalHistory} />
                <SummaryDetail label="Immunization history (Paed)" value={summary.immunizationHistory} />
              </>
            )}
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Examination</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <SummaryDetail label="General examination" value={summary.generalExamination} />
          {isOrthopaedic && <SummaryDetail label="Head to foot examination (Paed)" value={summary.headToFootExamination} />}
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="CVS findings" value={summary.cvsFindings} />
            <SummaryDetail label="RS findings" value={summary.rsFindings} />
            <SummaryDetail label="P/A findings" value={summary.paFindings} />
            <SummaryDetail label="CNS findings" value={summary.cnsFindings} />
          </div>
          <SummaryDetail label="Local examination" value={summary.localExamination} />
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-6">
            <SummaryDetail label="Gait" value={summary.gait} />
            <SummaryDetail label="Height (cm)" value={summary.heightCm} />
            <SummaryDetail label="Weight (kg)" value={summary.weightKg} />
            <SummaryDetail label="Pulse rate" value={summary.pulseRate} />
            <SummaryDetail label="Respiratory rate" value={summary.respiratoryRate} />
            <SummaryDetail label="Temperature (°F)" value={summary.temperatureF} />
            <SummaryDetail label="SpO₂ (%)" value={summary.spO2Percent} />
            <SummaryDetail label="Blood pressure" value={summary.bloodPressure} />
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Course in Hospital</CardTitle>
        </CardHeader>
        <CardContent>
          <SummaryDetail label="Course in hospital" value={summary.courseInHospital} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Procedures / OT</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Procedure name" value={summary.procedureName} />
            <SummaryDetail
              label="Procedure date/time"
              value={summary.procedureDateTime ? new Date(summary.procedureDateTime).toLocaleString('en-IN') : null}
            />
            <SummaryDetail label="Primary surgeon" value={summary.primarySurgeon} />
            <SummaryDetail label="Assistant surgeon(s)" value={summary.assistantSurgeons} />
            <SummaryDetail label="Anaesthetist" value={summary.anaesthetist} />
            <SummaryDetail label="Anaesthesia" value={summary.anaesthesia} />
            {isOrthopaedic && <SummaryDetail label="Scrub nurse" value={summary.scrubNurse} />}
            <SummaryDetail label="Surgical position" value={summary.surgicalPosition} />
          </div>
          <SummaryDetail label="Intra-operative findings" value={summary.intraOperativeFindings} />
          <SummaryDetail label="Operative notes" value={summary.operativeNotes} />
        </CardContent>
      </Card>
    </>
  );
}

interface DischargeSummaryDetailsProps {
  summary: DischargeSummary;
  staff: StaffDirectoryEntry[];
}

/**
 * Read-only rendering of a discharge summary's full content — used for the Finalized view
 * page (no more PUT calls once finalized) and doubles as the on-screen layout the PDF export
 * mirrors. Section order matches the approved plan / DischargeSummaryForm's edit layout.
 */
export function DischargeSummaryDetails({ summary, staff }: DischargeSummaryDetailsProps) {
  // The extra details only the Orthopaedic form asks for (ADR-283).
  const isOrthopaedic = summary.template === 'Orthopaedic';
  // Obstetrics and Gynaecology have sections of their own (ADR-284), sharing the medications and
  // the finalization with the rest.
  const obGynTemplate = isObGynTemplate(summary.template) ? summary.template : null;
  const hasFrequency = isOrthopaedic || obGynTemplate !== null;
  return (
    <div className="flex flex-col gap-6">
      {obGynTemplate ? (
        <ObGynSummaryDetails summary={summary} template={obGynTemplate} />
      ) : (
        <ClinicalDetails summary={summary} isOrthopaedic={isOrthopaedic} />
      )}

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Discharge Medications</CardTitle>
        </CardHeader>
        <CardContent>
          {summary.medications.length === 0 ? (
            <p className="text-sm text-muted-foreground">No medications recorded.</p>
          ) : (
            <div className="overflow-x-auto rounded-md border border-border">
              <table className="w-full min-w-[720px] text-sm">
                <thead className="bg-sidebar-active text-xs uppercase text-sidebar-active-foreground">
                  <tr>
                    <th className="px-2 py-2 text-left">Drug</th>
                    <th className="px-2 py-2 text-left">Dose</th>
                    <th className="px-2 py-2 text-left">Route</th>
                    {hasFrequency && <th className="px-2 py-2 text-left">Frequency</th>}
                    {!obGynTemplate && (
                      <>
                        <th className="px-2 py-2 text-left">M</th>
                        <th className="px-2 py-2 text-left">N</th>
                        <th className="px-2 py-2 text-left">E</th>
                        <th className="px-2 py-2 text-left">N</th>
                      </>
                    )}
                    <th className="px-2 py-2 text-left">Days</th>
                    {obGynTemplate && <th className="px-2 py-2 text-left">Quantity</th>}
                    <th className="px-2 py-2 text-left">Food</th>
                  </tr>
                </thead>
                <tbody>
                  {[...summary.medications]
                    .sort((a, b) => a.sortOrder - b.sortOrder)
                    .map((medication) => (
                      <tr key={medication.id} className="border-t border-border">
                        <td className="px-2 py-1.5">{medication.drugName}</td>
                        <td className="px-2 py-1.5">{medication.dose}</td>
                        <td className="px-2 py-1.5">{medication.route}</td>
                        {hasFrequency && <td className="px-2 py-1.5">{medication.frequency}</td>}
                        {!obGynTemplate && (
                          <>
                            <td className="px-2 py-1.5">{medication.morningQty}</td>
                            <td className="px-2 py-1.5">{medication.noonQty}</td>
                            <td className="px-2 py-1.5">{medication.eveningQty}</td>
                            <td className="px-2 py-1.5">{medication.nightQty}</td>
                          </>
                        )}
                        <td className="px-2 py-1.5">{medication.durationDays}</td>
                        {obGynTemplate && <td className="px-2 py-1.5">{medication.quantity}</td>}
                        <td className="px-2 py-1.5">{foodInstructionLabels[medication.foodInstruction] ?? medication.foodInstruction}</td>
                      </tr>
                    ))}
                </tbody>
              </table>
            </div>
          )}
        </CardContent>
      </Card>

      {!obGynTemplate && (
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Discharge Advice</CardTitle>
          </CardHeader>
          <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Diet" value={summary.diet} />
            <SummaryDetail label="Wound care" value={summary.woundCare} />
            <SummaryDetail label="Activity" value={summary.activity} />
            <SummaryDetail label="Physiotherapy" value={summary.physiotherapy} />
            <SummaryDetail label="Review instructions" value={summary.reviewInstructions} />
            <SummaryDetail label="Emergency instructions" value={summary.emergencyInstructions} />
            <SummaryDetail label="Condition at discharge" value={summary.conditionAtDischarge} />
          </CardContent>
        </Card>
      )}

      <Card>
        <CardHeader className="flex flex-row items-center justify-between">
          <CardTitle className="text-base">Finalization</CardTitle>
          {summary.status === 'Finalized' && <Badge variant="success">Finalized</Badge>}
        </CardHeader>
        <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <SummaryDetail label="Prepared by" value={staffName(summary.preparedByUserId, staff)} />
          <SummaryDetail label="Checked by" value={staffName(summary.checkedByUserId, staff)} />
          <SummaryDetail label="Consultant approved by" value={staffName(summary.consultantApprovedByUserId, staff)} />
          <SummaryDetail label="Finalized at" value={summary.finalizedAt ? new Date(summary.finalizedAt).toLocaleString('en-IN') : null} />
        </CardContent>
      </Card>
    </div>
  );
}
