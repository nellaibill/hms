import type { ReactNode } from 'react';
import { formatUhid } from '@/lib/uhid';
import {
  formatLabelAgeSex,
  formatLabelDateTime,
  formatLabelVisitNumber,
  shortDoctorName,
} from '../labelFormat';
import { LabelField, LabelSheet } from './LabelSheet';

/** What the IP label and the OP test label have in common: the patient and the visit. */
interface PatientOnLabel {
  uhid: string;
  /** Printed in capitals; pass it without the title. */
  patientName: string;
  age?: number | null;
  gender?: string | null;
  /** The OP No / IP No as stored ("OP-2026-12"); blank until it is issued. */
  visitNumber?: string | null;
  /** Prints as "Case:" with nothing after it when there is none. */
  caseText?: string | null;
  consultantName?: string | null;
}

export interface IpLabelFields extends PatientOnLabel {
  roomNo?: string | null;
  address: string;
  admittedAt?: string | null;
}

export interface OpTestLabelFields extends PatientOnLabel {
  /** The test was billed on an IP visit: its number prints as "IP No". */
  isIpVisit?: boolean;
  tokenLabel?: string | null;
  visitedAt?: string | null;
  testName: string;
  doneAt?: string | null;
}

/** Two sides of a row, the right one starting at the same place down the whole label. */
const SPLIT_ROW = 'grid grid-cols-[53%_minmax(0,1fr)] items-baseline';

/** The label's rows. Each long text has a most number of lines, then is cut with "…"; with every
 * one of them full, nine lines at this spacing still fit the 44 mm inside the margins. */
const ROWS = 'flex flex-col gap-[1.9mm] leading-[1.2]';

/** The rows every label starts with: the numbers, then the patient. The name gets three lines, as
 * a long one ("BALASUBRAMANIAN ESAKKIMUTHU") starts below "Pt.Name:" and takes a line a word. */
function PatientRows({
  fields,
  numberName,
  last,
}: {
  fields: PatientOnLabel;
  numberName: string;
  last: ReactNode;
}) {
  return (
    <>
      <div className="flex items-baseline justify-between gap-[2mm]">
        <LabelField name="UHID" className="shrink-0 whitespace-nowrap">
          {formatUhid(fields.uhid)}
        </LabelField>
        <LabelField name={numberName} className="shrink-0 whitespace-nowrap">
          {formatLabelVisitNumber(fields.visitNumber)}
        </LabelField>
        {last}
      </div>
      <div className={SPLIT_ROW}>
        <LabelField name="Pt.Name" className="mr-[3mm] line-clamp-3 break-words">
          <b>{fields.patientName.toUpperCase()}</b>
        </LabelField>
        <div className="flex items-baseline gap-[3mm]">
          <span className="shrink-0 whitespace-nowrap">
            {formatLabelAgeSex(fields.age, fields.gender)}
          </span>
          <LabelField name="Case" className="line-clamp-3 min-w-0 break-words">
            {fields.caseText}
          </LabelField>
        </div>
      </div>
    </>
  );
}

function DateAndConsultantRow({
  dateName,
  at,
  consultantName,
}: {
  dateName: string;
  at?: string | null;
  consultantName?: string | null;
}) {
  return (
    <div className={SPLIT_ROW}>
      <LabelField name={dateName} className="whitespace-nowrap">
        {formatLabelDateTime(at)}
      </LabelField>
      <LabelField name="Consultant" className="line-clamp-2 break-words">
        {shortDoctorName(consultantName)}
      </LabelField>
    </div>
  );
}

/** The IP patient's label, in the hospital's own format (ADR-273). */
export function IpLabel({ fields }: { fields: IpLabelFields }) {
  return (
    <LabelSheet>
      <div className={ROWS}>
        <PatientRows
          fields={fields}
          numberName="IP No"
          last={
            <LabelField name="Room No" className="line-clamp-2 min-w-0 break-words">
              {fields.roomNo}
            </LabelField>
          }
        />
        <LabelField name="Address" className="line-clamp-2 break-words">
          {fields.address}
        </LabelField>
        <DateAndConsultantRow
          dateName="DOA"
          at={fields.admittedAt}
          consultantName={fields.consultantName}
        />
      </div>
    </LabelSheet>
  );
}

/** The label for a scan or lab test that is done, in the hospital's own format (ADR-273). */
export function OpTestLabel({ fields }: { fields: OpTestLabelFields }) {
  return (
    <LabelSheet>
      <div className={ROWS}>
        <PatientRows
          fields={fields}
          numberName={fields.isIpVisit ? 'IP No' : 'OP No'}
          last={
            <LabelField name="Token No" className="shrink-0 whitespace-nowrap">
              {fields.tokenLabel}
            </LabelField>
          }
        />
        <DateAndConsultantRow
          dateName="DOV"
          at={fields.visitedAt}
          consultantName={fields.consultantName}
        />
        {/* Done On floats, so a long list of tests runs on under it, across the whole label. */}
        <div className="line-clamp-3 break-words">
          <div>
            <LabelField name="Done On" className="float-right ml-[3mm] whitespace-nowrap">
              {formatLabelDateTime(fields.doneAt)}
            </LabelField>
            <LabelField name="Test Name">{fields.testName}</LabelField>
          </div>
        </div>
      </div>
    </LabelSheet>
  );
}
