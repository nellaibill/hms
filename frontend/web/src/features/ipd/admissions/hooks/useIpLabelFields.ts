import type { Admission } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { formatLabelAddress, type IpLabelFields } from '@/features/labels';
import { statesApi } from '@/services/apiClient';

/** What the admission's IP label prints (ADR-273). Null until the admission is read and its
 * address's district has been looked up, so a label never prints half an address. */
export function useIpLabelFields(admission: Admission | undefined): IpLabelFields | null {
  const stateId = admission?.patientAddress?.stateId;
  const districtId = admission?.patientAddress?.districtId;
  // The same cached list DistrictName reads.
  const { data: districts, isLoading } = useQuery({
    queryKey: ['districts', 'select-list', stateId],
    queryFn: () => statesApi.getDistricts(stateId as string),
    enabled: Boolean(stateId && districtId),
  });

  if (!admission || isLoading) return null;
  return {
    uhid: admission.uhid,
    patientName: admission.patientName,
    age: admission.age,
    gender: admission.gender,
    visitNumber: admission.ipNumber,
    roomNo: admission.bedNumber,
    caseText: admission.reasonForAdmission,
    address: formatLabelAddress(
      admission.patientAddress,
      districts?.find((district) => district.id === districtId)?.name,
    ),
    admittedAt: admission.admissionDateTime,
    consultantName: admission.consultantName,
  };
}
