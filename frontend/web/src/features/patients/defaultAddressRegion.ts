/**
 * The State and District a new patient's address starts on (ADR-190): the hospital's own, since
 * most patients come from around it. Picked by name because State and District hold the ids of
 * Masters records, which differ from hospital to hospital. Either can still be changed; a name
 * not found in the lists simply leaves the field blank.
 */
export const DEFAULT_PATIENT_STATE_NAME = 'Tamil Nadu';
export const DEFAULT_PATIENT_DISTRICT_NAME = 'Tirunelveli';

/** The record in `records` with this name, ignoring case and surrounding spaces. */
export function findRecordByName<T extends { name: string }>(records: readonly T[] | undefined, name: string): T | undefined {
  const wanted = name.trim().toLowerCase();
  return records?.find((record) => record.name.trim().toLowerCase() === wanted);
}
