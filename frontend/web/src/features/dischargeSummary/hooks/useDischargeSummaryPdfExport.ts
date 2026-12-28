import type { Admission, Consultant, DischargeSummary, Patient } from '@hms/shared';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import defaultLogoUrl from '@/assets/logo.png';
import { branding } from '@/config/branding';
import { resolveBrandLogoUrl } from '@/features/branding/brandLogo';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { loadImageForPdf } from '@/lib/loadImageForPdf';
import { consultantsApi } from '@/services/apiClient';
import { exportDischargeSummaryPdf, type LetterheadDoctor } from '../exportDischargeSummaryPdf';
import { exportObGynDischargeSummaryPdf } from '../exportObGynDischargeSummaryPdf';
import { exportOrthoDischargeSummaryPdf } from '../exportOrthoDischargeSummaryPdf';
import { prepareLogoForPrint } from '../logoForPrint';
import { isObGynTemplate, type ObGynTemplate } from '../obgynTemplateText';
import { resolvePatientAddress } from '../patientAddress';
import { staffFullName } from '../reportFormat';
import { headerFromRecords, resolveReportHeader } from '../reportHeader';
import { useStaffDirectoryQuery } from './useStaffDirectoryQuery';

const LOOKUP_STALE_MS = 5 * 60 * 1000;

function toLetterheadDoctor(consultant: Consultant): LetterheadDoctor {
  return { name: consultant.name, specialization: consultant.specialization };
}

/**
 * Gathers what the discharge summary letterhead needs beyond the summary itself: the Print
 * logo (rasterized for jsPDF), the active consultant roster for the footer band, the
 * admission's consultant for the header panel, and the patient's district/state names. Each
 * lookup shares its query key with the component that already caches it (ConsultantSelect,
 * StateName, DistrictName), and any lookup that fails just drops that part of the letterhead —
 * the PDF itself still downloads. Orthopaedic, Obstetrics and Gynaecology summaries print on their
 * department's own form instead (ADR-283, ADR-284), which needs only the logo and the address.
 */
export function useDischargeSummaryPdfExport() {
  const queryClient = useQueryClient();
  const { data: brandingConfig } = useBrandingQuery();
  const directoryQuery = useStaffDirectoryQuery();
  const [isExporting, setIsExporting] = useState(false);

  async function resolveConsultants(admission: Admission): Promise<{ consultant: LetterheadDoctor | null; consultants: LetterheadDoctor[] }> {
    const active = await queryClient
      .fetchQuery({
        queryKey: ['consultants', 'select-list', undefined],
        queryFn: () => consultantsApi.getConsultants({ pageSize: 100, isActive: true }),
        staleTime: LOOKUP_STALE_MS,
      })
      .then((page) => page.items)
      .catch(() => [] as Consultant[]);
    // An inactive consultant (since left the hospital) isn't in the active roster — look them up directly.
    const treating =
      active.find((c) => c.id === admission.consultantId) ??
      (admission.consultantId ? await consultantsApi.getConsultantById(admission.consultantId).catch(() => null) : null);
    return {
      consultant: treating ? toLetterheadDoctor(treating) : admission.consultantName ? { name: admission.consultantName } : null,
      consultants: active.map(toLetterheadDoctor),
    };
  }

  async function exportOrthopaedicPdf(summary: DischargeSummary, patient: Patient, admission: Admission) {
    const [logo, compactLogo, patientAddress] = await Promise.all([
      loadImageForPdf(resolveBrandLogoUrl(brandingConfig, 'print') ?? defaultLogoUrl),
      // The hospital's own symbol, when it has uploaded one, makes the watermark.
      brandingConfig?.compactLogoUrl ? loadImageForPdf(brandingConfig.compactLogoUrl) : null,
      resolvePatientAddress(queryClient, patient),
    ]);
    const [printLogo, compactPrintLogo] = await Promise.all([
      logo ? prepareLogoForPrint(logo) : null,
      compactLogo ? prepareLogoForPrint(compactLogo) : null,
    ]);
    const staff = directoryQuery.data ?? [];
    exportOrthoDischargeSummaryPdf({
      summary,
      header: resolveReportHeader(summary.reportHeader, headerFromRecords(patient, admission, patientAddress)),
      admissionNumber: admission.admissionNumber,
      hospitalName: brandingConfig?.hospitalName ?? branding.hospitalName,
      logo: printLogo && { logo: printLogo.logo, emblem: compactPrintLogo?.logo ?? printLogo.emblem },
      preparedBy: staffFullName(summary.preparedByUserId, staff),
      checkedBy: staffFullName(summary.checkedByUserId, staff),
    });
  }

  async function exportObGynPdf(summary: DischargeSummary, template: ObGynTemplate, patient: Patient, admission: Admission) {
    const [logo, patientAddress] = await Promise.all([
      loadImageForPdf(resolveBrandLogoUrl(brandingConfig, 'print') ?? defaultLogoUrl),
      resolvePatientAddress(queryClient, patient),
    ]);
    const printLogo = logo ? await prepareLogoForPrint(logo) : null;
    const staff = directoryQuery.data ?? [];
    exportObGynDischargeSummaryPdf({
      summary,
      template,
      header: resolveReportHeader(summary.reportHeader, headerFromRecords(patient, admission, patientAddress)),
      admissionNumber: admission.admissionNumber,
      hospitalName: brandingConfig?.hospitalName ?? branding.hospitalName,
      logo: printLogo?.logo ?? null,
      preparedBy: staffFullName(summary.preparedByUserId, staff),
      checkedBy: staffFullName(summary.checkedByUserId, staff),
    });
  }

  async function exportPdf(summary: DischargeSummary, patient: Patient, admission: Admission) {
    setIsExporting(true);
    try {
      if (summary.template === 'Orthopaedic') {
        await exportOrthopaedicPdf(summary, patient, admission);
        return;
      }
      if (isObGynTemplate(summary.template)) {
        await exportObGynPdf(summary, summary.template, patient, admission);
        return;
      }
      const [logo, { consultant, consultants }, patientAddress] = await Promise.all([
        loadImageForPdf(resolveBrandLogoUrl(brandingConfig, 'print') ?? defaultLogoUrl),
        resolveConsultants(admission),
        resolvePatientAddress(queryClient, patient),
      ]);
      exportDischargeSummaryPdf(
        summary,
        patient,
        admission,
        directoryQuery.data ?? [],
        {
          hospitalName: brandingConfig?.hospitalName ?? branding.hospitalName,
          address: brandingConfig?.address,
          phoneNumber: brandingConfig?.phoneNumber,
          logo,
          consultant,
          consultants,
        },
        patientAddress,
      );
    } finally {
      setIsExporting(false);
    }
  }

  return { exportPdf, isExporting };
}
