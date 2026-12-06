/**
 * The OPD Patient List's order: by Appointment Date & Time, oldest first (the default, so the
 * page opens on the queue in the order patients arrived) or newest first; or by OPD token
 * (ADR-199) — Priority first, then Regular, each in number order, lines without a token last.
 * The server sorts, since the list is paged; the values are the API's `sort` convention
 * (docs/ApiStandards.md: a field name, "-" for descending), mirroring the backend's
 * OpdPatientListSort. The page always sends one, so the API's own newest-first default (no sort
 * given) doesn't apply here.
 */
export type AppointmentSortOrder = 'newest' | 'oldest' | 'token';

export const DEFAULT_APPOINTMENT_SORT: AppointmentSortOrder = 'oldest';

export function appointmentSortParam(order: AppointmentSortOrder): string {
  switch (order) {
    case 'token':
      return 'token';
    case 'newest':
      return '-appointmentTime';
    default:
      return 'appointmentTime';
  }
}

/** The Appointment Date & Time header's click: flips oldest/newest, and from the token order
 * goes back to oldest first. */
export function toggleAppointmentSort(order: AppointmentSortOrder): AppointmentSortOrder {
  return order === 'oldest' ? 'newest' : 'oldest';
}
