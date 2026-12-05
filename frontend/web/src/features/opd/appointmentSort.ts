/**
 * The OPD Patient List's order by Appointment Date & Time: oldest first (the default, so the page
 * opens on the queue in the order patients are due) or newest first. The server sorts, since the
 * list is paged; the values are the API's `sort` convention (docs/ApiStandards.md: a field name,
 * "-" for descending), mirroring the backend's OpdPatientListSort. The page always sends one, so
 * the API's own newest-first default (no sort given) doesn't apply here.
 */
export type AppointmentSortOrder = 'newest' | 'oldest';

export const DEFAULT_APPOINTMENT_SORT: AppointmentSortOrder = 'oldest';

export function appointmentSortParam(order: AppointmentSortOrder): string {
  return order === 'oldest' ? 'appointmentTime' : '-appointmentTime';
}

export function toggleAppointmentSort(order: AppointmentSortOrder): AppointmentSortOrder {
  return order === 'oldest' ? 'newest' : 'oldest';
}
