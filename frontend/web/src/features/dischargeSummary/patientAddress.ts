import type { Patient } from '@hms/shared';
import type { QueryClient } from '@tanstack/react-query';
import { statesApi } from '@/services/apiClient';

const LOOKUP_STALE_MS = 5 * 60 * 1000;

/** The patient's address on one line, with district and state by name. The lookups share their
 * query keys with StateName/DistrictName, and one that fails is just left out of the address. */
export async function resolvePatientAddress(queryClient: QueryClient, patient: Patient): Promise<string> {
  const { addressLine1, addressLine2, addressLine3, stateId, districtId, pincode } = patient.address;
  const [states, districts] = stateId
    ? await Promise.all([
        queryClient
          .fetchQuery({ queryKey: ['states', 'select-list'], queryFn: () => statesApi.getStates(), staleTime: LOOKUP_STALE_MS })
          .catch(() => []),
        queryClient
          .fetchQuery({ queryKey: ['districts', 'select-list', stateId], queryFn: () => statesApi.getDistricts(stateId), staleTime: LOOKUP_STALE_MS })
          .catch(() => []),
      ])
    : [[], []];
  const place = [districts.find((d) => d.id === districtId)?.name, states.find((s) => s.id === stateId)?.name].filter(Boolean).join(', ');
  const placeWithPincode = [place, pincode].filter(Boolean).join(' - ');
  return [addressLine1, addressLine2, addressLine3, placeWithPincode].filter((part) => part?.trim()).join(', ');
}
