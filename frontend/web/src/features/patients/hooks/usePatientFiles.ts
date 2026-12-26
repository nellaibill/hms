import type { DocumentResponse } from '@hms/shared';
import { useMemo } from 'react';
import { useAuth } from '@/features/auth/AuthContext';
import { hasResults, isLabResultItem, useLabOrdersByPatientQuery, type LabOrder } from '@/features/laboratory';
import { usePatientDocumentsQuery } from './usePatientDocumentsQuery';

/** A lab order's report on the patient's page (ADR-275). */
export interface PatientLabReport {
  orderId: string;
  labOrderNumber: string;
  /** The report's Report Generation Time: when results were last saved. */
  generatedAt: string;
  /** The tests that have results, which are the ones the report prints. */
  testNames: string[];
  /** Every test on the order, with results or not. */
  testCount: number;
}

/** One line of a patient's Documents: an uploaded file, or a lab report. */
export type PatientFile = { key: string; at: string; visitId?: string | null } & (
  | { kind: 'document'; document: DocumentResponse }
  | { kind: 'labReport'; report: PatientLabReport }
);

/** The order's report, once at least one of its tests has results; before that there is none. */
function toLabReportFile(order: LabOrder): PatientFile | null {
  const items = order.items.filter(isLabResultItem);
  const entered = items.filter(hasResults);
  if (entered.length === 0) return null;
  const generatedAt = order.resultsSavedAt ?? order.createdAt;
  return {
    kind: 'labReport',
    key: `lab-${order.id}`,
    at: generatedAt,
    visitId: order.visitId,
    report: {
      orderId: order.id,
      labOrderNumber: order.labOrderNumber,
      generatedAt,
      testNames: entered.map((item) => item.testName),
      testCount: items.length,
    },
  };
}

/**
 * Everything the patient's page lists as documents, newest first: the uploaded files and the lab
 * reports (ADR-275). A lab report isn't a stored file: it is drawn from the order's results, which
 * the lab can edit at any time, so the list links to the report itself and can't go out of date.
 * Lab reports are left out for a viewer who can't open the lab's pages, as on the Timeline.
 */
export function usePatientFiles(patientId: string) {
  const { hasFeature, hasPermission } = useAuth();
  const canViewLab = hasFeature('laboratory') && hasPermission('diagnostics.view');
  const documentsQuery = usePatientDocumentsQuery(patientId);
  const labOrdersQuery = useLabOrdersByPatientQuery(canViewLab ? patientId : undefined);
  const documents = documentsQuery.data;
  const labOrders = canViewLab ? labOrdersQuery.data : undefined;

  const files = useMemo(() => {
    const list: PatientFile[] = (documents ?? []).map((document) => ({
      kind: 'document',
      key: document.id,
      at: document.createdAt,
      visitId: document.visitId,
      document,
    }));
    for (const order of labOrders ?? []) {
      const file = toLabReportFile(order);
      if (file) list.push(file);
    }
    return list.sort((a, b) => new Date(b.at).getTime() - new Date(a.at).getTime());
  }, [documents, labOrders]);

  return {
    files,
    isPending: documentsQuery.isPending || (canViewLab && labOrdersQuery.isPending),
    /** The uploaded files still show when only the lab reports couldn't be loaded. */
    labReportsFailed: canViewLab && labOrdersQuery.isError,
  };
}
