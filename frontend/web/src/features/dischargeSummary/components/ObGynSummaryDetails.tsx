import type { DischargeSummary } from '@hms/shared';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import type { ObGynTemplate } from '../obgynTemplateText';
import { SummaryDetail } from './SummaryDetail';

/** The read-only clinical sections of an Obstetrics or Gynaecology discharge summary (ADR-284), in
 * the order of its form. */
export function ObGynSummaryDetails({ summary, template }: { summary: DischargeSummary; template: ObGynTemplate }) {
  const isObstetrics = template === 'Obstetrics';
  const details = summary.obstetricsGynaecology;
  return (
    <>
      <Card>
        <CardHeader>
          <CardTitle className="text-base">Diagnosis &amp; History</CardTitle>
        </CardHeader>
        <CardContent className="grid grid-cols-1 gap-4">
          <SummaryDetail label="Diagnosis" value={summary.finalDiagnosis} />
          <SummaryDetail label="Procedure done" value={summary.proceduresDone} />
          <SummaryDetail
            label="Date of procedure"
            value={summary.procedureDateTime ? new Date(summary.procedureDateTime).toLocaleString('en-IN') : null}
          />
          <SummaryDetail label="Indication" value={details.indication} />
          <SummaryDetail label={isObstetrics ? 'History' : 'Presenting illness'} value={summary.historyOfPresentingIllness} />
          {isObstetrics && <SummaryDetail label="Antenatal history" value={details.antenatalHistory} />}
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Medicine on admission" value={details.medicineOnAdmission} />
            <SummaryDetail label="Past history" value={summary.pastMedicalHistory} />
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Personal History</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Menstrual history" value={details.menstrualCycles} />
            <SummaryDetail label="LMP" value={details.lmp} />
            {isObstetrics ? (
              <SummaryDetail label="EDC" value={details.edc} />
            ) : (
              <>
                <SummaryDetail label="PMP" value={details.pmp} />
                <SummaryDetail label="HMB" value={details.hmb} />
                <SummaryDetail label="Dysmenorrhoea" value={details.dysmenorrhoea} />
              </>
            )}
            <SummaryDetail label="Marital history" value={details.maritalHistory} />
            <SummaryDetail label={isObstetrics ? 'Parity index' : 'Obstetric history'} value={details.obstetricHistory} />
            <SummaryDetail label="Family history" value={summary.familyHistory} />
          </div>
          {isObstetrics && details.previousDeliveries.length > 0 && (
            <div className="overflow-x-auto rounded-md border border-border">
              <table className="w-full min-w-[640px] text-sm">
                <thead className="bg-sidebar-active text-xs uppercase text-sidebar-active-foreground">
                  <tr>
                    <th className="px-2 py-2 text-left">S.No</th>
                    <th className="px-2 py-2 text-left">Year</th>
                    <th className="px-2 py-2 text-left">GA</th>
                    <th className="px-2 py-2 text-left">Mode of Delivery</th>
                    <th className="px-2 py-2 text-left">Indication</th>
                    <th className="px-2 py-2 text-left">Baby Details</th>
                  </tr>
                </thead>
                <tbody>
                  {details.previousDeliveries.map((delivery, index) => (
                    <tr key={index} className="border-t border-border">
                      <td className="px-2 py-1.5">{index + 1}</td>
                      <td className="px-2 py-1.5">{delivery.year}</td>
                      <td className="px-2 py-1.5">{delivery.gestationalAge}</td>
                      <td className="px-2 py-1.5">{delivery.modeOfDelivery}</td>
                      <td className="px-2 py-1.5">{delivery.indication}</td>
                      <td className="px-2 py-1.5">{delivery.babyDetails}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Clinical Examination &amp; Investigations</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <SummaryDetail label="General examination" value={summary.generalExamination} />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <SummaryDetail label="Blood pressure" value={summary.bloodPressure} />
            <SummaryDetail label="Pulse rate" value={summary.pulseRate} />
            <SummaryDetail label="P/A" value={summary.paFindings} />
            {!isObstetrics && <SummaryDetail label="P/S" value={details.psFindings} />}
            <SummaryDetail label="P/V" value={details.pvFindings} />
          </div>
          <SummaryDetail label="Investigations" value={details.investigations} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Course in the Hospital &amp; Operative Notes</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <SummaryDetail label="Course in the hospital" value={summary.courseInHospital} />
          <SummaryDetail label="Treatment given" value={details.treatmentGiven} />
          {!isObstetrics && <SummaryDetail label="Name of the procedure done" value={summary.procedureName} />}
          <SummaryDetail label={isObstetrics ? 'Procedure done' : 'Details of the procedure'} value={summary.operativeNotes} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Condition at Discharge &amp; Advice</CardTitle>
        </CardHeader>
        <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <SummaryDetail label="Condition at discharge" value={summary.conditionAtDischarge} />
          <SummaryDetail label="Discharge advice" value={details.dischargeAdvice} />
          <SummaryDetail label="Hb at discharge (g/dL)" value={details.hbAtDischarge} />
          <SummaryDetail label="BP at discharge (mmHg)" value={details.bpAtDischarge} />
          <SummaryDetail label="Follow-up" value={summary.reviewInstructions} />
          <SummaryDetail label="Emergency review" value={summary.emergencyInstructions} />
        </CardContent>
      </Card>
    </>
  );
}
