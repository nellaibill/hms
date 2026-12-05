import type {
  AllergySeverity,
  AllergyType,
  BloodGroup,
  Gender,
  IdProofType,
  MaritalStatus,
  ModeOfArrivalSource,
  Relationship,
  Title,
} from '../../enums/patients';

/** Mirrors HMS.Modules.Patients.Contracts.AddressRequest/AddressResponse. Address line 1,
 * State, District and Pincode can be blank where the hospital makes them optional (ADR-135):
 * a blank line 1/pincode comes back as '', a missing state/district as null. */
export interface Address {
  addressLine1: string;
  addressLine2?: string | null;
  addressLine3?: string | null;
  stateId: string | null;
  districtId: string | null;
  pincode: string;
}

/** Mirrors HMS.Modules.Patients.Contracts.AllergyResponse (id present) / AllergyRequest (id absent, see AllergyInput below). */
export interface Allergy {
  id: string;
  allergyType: AllergyType;
  specify?: string | null;
  severity: AllergySeverity;
}

export type AllergyInput = Omit<Allergy, 'id'>;

/** Mirrors HMS.Modules.Patients.Contracts.EmergencyContactResponse (id present) / EmergencyContactRequest (id absent, see EmergencyContactInput below). */
export interface EmergencyContact {
  id: string;
  relationship: Relationship;
  name: string;
  phone: string;
}

export type EmergencyContactInput = Omit<EmergencyContact, 'id'>;

/** Mirrors HMS.Modules.Patients.Contracts.PatientResponse. */
export interface Patient {
  id: string;
  uhid: string;

  title: Title;
  firstName: string;
  lastName: string;
  dateOfBirth: string;
  age: number;
  gender: Gender;
  bloodGroup: BloodGroup;
  maritalStatus: MaritalStatus;

  primaryPhone: string;
  secondaryPhone?: string | null;
  email?: string | null;
  profession?: string | null;

  idProofType?: IdProofType | null;
  idProofNumber?: string | null;

  modeOfArrivalSource: ModeOfArrivalSource;
  modeOfArrivalChannel?: string | null;
  modeOfArrivalSpecify?: string | null;

  address: Address;
  allergies: Allergy[];
  emergencyContacts: EmergencyContact[];

  /** True when this patient still has placeholder values (from bulk import) sitting in
   * required fields — the UI shows a "please verify this patient's details" prompt while
   * true. Cleared automatically the next time this patient is edited and saved. */
  requiresDataVerification: boolean;

  /** Opaque optimistic-concurrency token (the row's Postgres xmin at read time) — echo this
   * back on UpdatePatientRequest.rowVersion so a save against stale data is rejected with a
   * clear conflict instead of silently overwriting someone else's edit. Always present on a
   * real API response (see PatientResponse.RowVersion); the mock store populates a fake one
   * too, so this is never actually undefined at runtime. */
  rowVersion: string;

  createdAt: string;
  updatedAt?: string | null;
  /** User id of whoever last saved an edit — resolve to a display name via StaffName (there's
   * no dedicated Staff module yet, so this is a bare Identity user id, same as StaffName's own
   * existing use). Null/undefined for a patient that's never been edited since creation. */
  updatedBy?: string | null;

  /** Department/Consultant/AppointmentTime of this patient's most recent visit — only present
   * when PatientListQuery.includeLastVisit was set on the list request this came from; see
   * OPD Billing's PatientPicker for the one consumer of this today. */
  lastVisitDepartmentId?: string | null;
  lastVisitConsultantId?: string | null;
  lastVisitAppointmentTime?: string | null;
  /** The most recent visit itself, under the same rule (ADR-181): OPD Billing's PatientPicker
   * shows that visit's Billing Status. */
  lastVisitId?: string | null;
}

/** Mirrors HMS.Modules.Patients.Contracts.CreatePatientRequest. */
export interface CreatePatientRequest {
  title: Title;
  firstName: string;
  lastName: string;
  dateOfBirth: string;
  gender: Gender;
  bloodGroup: BloodGroup;
  maritalStatus: MaritalStatus;

  primaryPhone: string;
  secondaryPhone?: string | null;
  email?: string | null;
  profession?: string | null;

  idProofType?: IdProofType | null;
  idProofNumber?: string | null;

  modeOfArrivalSource: ModeOfArrivalSource;
  modeOfArrivalChannel?: string | null;
  modeOfArrivalSpecify?: string | null;

  address: Address;
  allergies: AllergyInput[];
  emergencyContacts: EmergencyContactInput[];
}

/** Mirrors HMS.Modules.Patients.Contracts.UpdatePatientRequest — Allergies/EmergencyContacts
 * have their own add/remove endpoints (AddAllergyRequest/AddEmergencyContactRequest below)
 * rather than being replaced wholesale here. */
export interface UpdatePatientRequest {
  title: Title;
  firstName: string;
  lastName: string;
  dateOfBirth: string;
  gender: Gender;
  bloodGroup: BloodGroup;
  maritalStatus: MaritalStatus;

  primaryPhone: string;
  secondaryPhone?: string | null;
  email?: string | null;
  profession?: string | null;

  idProofType?: IdProofType | null;
  idProofNumber?: string | null;

  modeOfArrivalSource: ModeOfArrivalSource;
  modeOfArrivalChannel?: string | null;
  modeOfArrivalSpecify?: string | null;

  address: Address;

  /** Must be the RowVersion from the Patient this edit was loaded from — see Patient.rowVersion. */
  rowVersion: string;
}

/** Mirrors HMS.Modules.Patients.Contracts.AddAllergyRequest — not wired to any UI yet (Create
 * sends the full Allergies[] up front instead), kept here so the DTO file matches the backend
 * surface completely for the next pass that adds per-row add/remove to the Edit page. */
export type AddAllergyRequest = AllergyInput;

/** Mirrors HMS.Modules.Patients.Contracts.AddEmergencyContactRequest — same "not wired yet" note as AddAllergyRequest. */
export type AddEmergencyContactRequest = EmergencyContactInput;

/** Mirrors HMS.Modules.Patients.Contracts.PatientListQuery. */
export interface PatientListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  /** @deprecated superseded by the separate name/age/uhid/phone fields below. */
  search?: string;
  name?: string;
  age?: number;
  uhid?: string;
  phone?: string;
  /** Narrows the list to patients still flagged with placeholder data (e.g. from bulk
   * import) — see Patient.requiresDataVerification. */
  requiresDataVerification?: boolean;
  /** Narrows the list to patients created or last updated today (UTC). */
  registeredToday?: boolean;
  /** Filters to patients who were either registered, or had at least one visit, within this
   * inclusive range (ISO date strings) — an "activity" scope, not pure registration date. See
   * HMS.Modules.Patients.Contracts.PatientListQuery.From's own doc comment. */
  from?: string;
  to?: string;
  /** Patients first registered in [registeredFrom, registeredTo) — ISO instants, so the
   * browser's local midnight decides the day (ADR-129). Registration date only, unlike from/to. */
  registeredFrom?: string;
  registeredTo?: string;
  gender?: Gender;
  bloodGroup?: BloodGroup;
  /** Narrows to patients with at least one visit in this department. */
  departmentId?: string;
  /** When true, resolves each patient's most recent visit onto the response — see
   * Patient.lastVisitDepartmentId/lastVisitConsultantId/lastVisitAppointmentTime. */
  includeLastVisit?: boolean;
}

/** Mirrors HMS.Modules.Patients.Contracts.PatientReportRowResponse. */
export interface PatientReportRow {
  patient: Patient;
  lastVisitAt?: string | null;
  lastVisitDepartmentId?: string | null;
}

/** Mirrors HMS.Modules.Patients.Contracts.PatientReportSummaryResponse. */
export interface PatientReportSummary {
  totalPatients: number;
  newPatients: number;
  returningPatients: number;
  totalVisits: number;
}
