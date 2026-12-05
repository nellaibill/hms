import {
  ADMISSION_TYPES,
  ALLERGY_CATEGORIES,
  ALLERGY_SEVERITIES,
  ApiError,
  ARRIVAL_SOURCE_CATEGORIES,
  BLOOD_GROUPS,
  ENCOUNTER_TYPES_UI,
  idProofNumberFormatError,
  MARITAL_STATUSES,
  buildPatientRegistrationCoreUiSchema,
  buildPatientRegistrationUiSchema,
  OFFLINE_AD_CHANNELS,
  ONLINE_AD_CHANNELS,
  PATIENT_GENDERS,
  PATIENT_RELATIVE_REFERRAL_SOURCES,
  REFERRAL_COLUMN_CATEGORIES,
  RELATIONSHIPS,
  TITLES,
  type EncounterTypeUi,
  type Patient,
  type PatientFieldRequirements,
  type PatientRegistrationCoreUiFormValues,
  type PatientRegistrationUiFormValues,
} from '@hms/shared';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, ChevronLeft, ChevronRight, ClipboardList, MapPin, Plus, Stethoscope, User, X } from 'lucide-react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { Controller, useController, useFieldArray, useForm, type Control, type FieldErrors } from 'react-hook-form';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { AppointmentTypeSelect } from '@/components/AppointmentTypeSelect';
import { ConsultantSelect } from '@/components/ConsultantSelect';
import { ConsultationTypeSelect } from '@/components/ConsultationTypeSelect';
import { DepartmentSelect } from '@/components/DepartmentSelect';
import { DistrictSelect } from '@/components/DistrictSelect';
import { StateSelect } from '@/components/StateSelect';
import { useLiveErrorRefresh } from '@/hooks/useLiveErrorRefresh';
import { statesApi } from '@/services/apiClient';
import { DEFAULT_PATIENT_DISTRICT_NAME, DEFAULT_PATIENT_STATE_NAME, findRecordByName } from '../defaultAddressRegion';
import { DocumentUploadStaging, emptyStagedDocuments, type StagedDocuments } from './DocumentUploadStaging';
import { Field, FormSection } from './FormSection';
import { SamePhonePatientsDialog, SamePhonePatientsNotice } from './SamePhonePatients';
import { TabErrorSummary } from './TabErrorSummary';
import { bloodGroupLabel } from '../bloodGroupLabel';
import { calculateDetailedAge, dateOfBirthInputBounds } from '../detailedAge';
import { encounterTypeLabel, encounterTypeShortLabel } from '../encounterTypeLabel';
import { hasConsultationType } from '../recordVisitFormSchema';
import { tabErrorMessages } from '../formErrorSummary';
import { offlineAdChannelLabel, onlineAdChannelLabel } from '../arrivalChannelLabel';
import { humanize } from '../humanize';
import { maritalStatusLabel } from '../maritalStatusLabel';
import { withNameCase } from '../nameCase';
import { titleLabel } from '../titleLabel';
import { isCompletePhone, samePhonePatientsQueryOptions } from '../samePhonePatients';

interface PatientRegistrationFormProps {
  isSubmitting: boolean;
  /** True while "Save and proceed to Registration" (Medical Information tab) is saving. */
  isSavingAndProceeding: boolean;
  apiError: ApiError | null;
  /** The patient record once "Save and proceed to Registration" has succeeded — null until
   * then (Registration Details can be reached without it, by jumping tab headers ahead of
   * Medical Information). Used to display the assigned UHID on Registration Details. */
  savedPatient: Patient | null;
  /** Called after Patient/Contact/Medical Information themselves validate — persists the
   * patient via the real API. Resolves to whether it succeeded; on true the form advances to
   * Registration Details itself, on false it stays put (the failure is already visible via
   * apiError). */
  onSaveAndProceed: (values: PatientRegistrationCoreUiFormValues, documents: StagedDocuments) => Promise<boolean>;
  onSubmit: (values: PatientRegistrationUiFormValues, documents: StagedDocuments) => void;
  /** Mirrors the form's own dirty state up to the parent page, which owns the actual
   * unsaved-changes navigation guard (useUnsavedChangesGuard) — see that hook's own comment
   * for why the guard itself has to live where the post-save navigate() call does. */
  onDirtyChange?: (isDirty: boolean) => void;
  /** Settings → Patient Registration Fields (ADR-135): which switchable fields this hospital
   * makes mandatory. Read once, when the form mounts — the parent page waits for it. */
  fieldRequirements: PatientFieldRequirements;
}

const TAB_ORDER = ['patient-info', 'contact-info', 'medical-info', 'registration-details'] as const;
type TabId = (typeof TAB_ORDER)[number];

// Which top-level form fields live on each tab — used to jump to the first tab with an error
// on a failed submit, and to flag tabs with a red dot so an error on a tab the user isn't
// currently viewing doesn't silently block submission with no visible cause.
const TAB_ERROR_FIELDS: Record<TabId, (keyof PatientRegistrationUiFormValues)[]> = {
  'patient-info': ['title', 'firstName', 'lastName', 'dateOfBirth', 'gender', 'bloodGroup', 'maritalStatus'],
  'contact-info': [
    'addressLine1',
    'addressLine2',
    'addressLine3',
    'district',
    'state',
    'pincode',
    'primaryPhone',
    'secondaryPhone',
    'email',
    'profession',
    'emergencyContactRelationship',
    'emergencyContactName',
    'emergencyContactPhone',
    'additionalEmergencyContacts',
  ],
  'medical-info': ['hasKnownAllergy', 'allergyCategory', 'allergySpecify', 'allergySeverity', 'additionalAllergies', 'arrivalSource'],
  'registration-details': ['registration'],
};

function tabWithFirstError(errors: FieldErrors<PatientRegistrationUiFormValues>): TabId | null {
  return TAB_ORDER.find((tab) => TAB_ERROR_FIELDS[tab].some((field) => Boolean(errors[field]))) ?? null;
}

function isTabId(value: string): value is TabId {
  return (TAB_ORDER as readonly string[]).includes(value);
}

// "Required" is checked here (Create-specific gating — see idProofNumberError below), and only
// where the hospital makes it mandatory (ADR-135); the actual format rules live in
// idProofNumberFormatError, shared with the Edit form's schema so the two can't drift apart.
function idProofNumberValidationError(documents: StagedDocuments, required: boolean): string | null {
  const number = documents.idProofNumber.trim();
  if (!number) {
    return required ? 'ID proof number is required.' : null;
  }
  return idProofNumberFormatError(documents.idProofType, number);
}

const defaultValues: PatientRegistrationUiFormValues = {
  title: 'Mr',
  firstName: '',
  lastName: '',
  dateOfBirth: '',
  gender: 'Male',
  bloodGroup: 'Unknown',
  maritalStatus: 'NA',
  addressLine1: '',
  addressLine2: '',
  addressLine3: '',
  district: '',
  state: '',
  pincode: '',
  primaryPhone: { number: '' },
  secondaryPhone: '',
  email: '',
  profession: '',
  emergencyContactRelationship: 'Father',
  emergencyContactName: '',
  emergencyContactPhone: '',
  additionalEmergencyContacts: [],
  hasKnownAllergy: false,
  allergyCategory: '',
  allergySpecify: '',
  allergySeverity: '',
  additionalAllergies: [],
  arrivalSource: { category: 'DoctorReferral' },
  registration: {
    encounterType: 'OP',
    departmentId: '',
    consultantId: '',
    additionalConsultants: [],
    appointmentTypeId: '',
    consultationTypeId: '',
    admissionType: '',
    category: '',
  },
};

/** Registration wizard step label: short form between sm and lg, full name from lg, hidden on
 * phones (icon only — the trigger's aria-label carries the full name). */
function StepLabel({ short, full }: { short: string; full: string }) {
  return (
    <>
      <span className="hidden sm:inline lg:hidden">{short}</span>
      <span className="hidden lg:inline">{full}</span>
    </>
  );
}

/**
 * New Patient Registration — matches LH Software.docx's Reception & Registration table
 * and the standalone Patient Mode of Arrival Form field-for-field. Grouped into four top
 * tabs (Patient / Contact / Medical / Registration Details) rather than one long scrolling
 * page (not the full spec's hard-gated/autosaving wizard — see docs/DecisionLog.md).
 *
 * Patient Information/Contact Information/Medical Information are wired to the real backend
 * (see PatientRegistrationCreatePage's toRequest() and the "Save and proceed to Registration"
 * button on Medical Information, which persists the patient at that point). Registration
 * Details stays UI-only — the Patients backend has no encounter/visit concept yet.
 */
export function PatientRegistrationForm({
  isSubmitting,
  isSavingAndProceeding,
  apiError,
  savedPatient,
  onSaveAndProceed,
  onSubmit,
  onDirtyChange,
  fieldRequirements,
}: PatientRegistrationFormProps) {
  const navigate = useNavigate();
  const registrationSchema = useMemo(() => buildPatientRegistrationUiSchema(fieldRequirements), [fieldRequirements]);
  const coreSchema = useMemo(() => buildPatientRegistrationCoreUiSchema(fieldRequirements), [fieldRequirements]);
  // A switchable field's label says "(optional)" when this hospital doesn't require it.
  const labelFor = (label: string, field: keyof PatientFieldRequirements) => (fieldRequirements[field] ? label : `${label} (optional)`);

  const {
    register,
    control,
    handleSubmit,
    watch,
    trigger,
    getValues,
    setValue,
    resetField,
    setError,
    clearErrors,
    formState: { errors, isDirty },
  } = useForm<PatientRegistrationUiFormValues>({
    resolver: zodResolver(registrationSchema),
    // A mandatory Blood group starts empty so it has to be picked; an optional one starts on
    // Unknown, as it always has.
    defaultValues: { ...defaultValues, bloodGroup: fieldRequirements.bloodGroup ? '' : 'Unknown' },
    // Deliberately not `mode: 'onChange'` — that ran a full schema validation pass on every
    // keystroke/selection, overlapping with goToTab's own explicit `trigger()` call on Next.
    // Two independent async validation passes writing to the same formState.errors can resolve
    // out of order, letting a stale (superseded) pass overwrite a fresh, correct one — causing
    // Next to intermittently show a phantom error on a field that was actually filled in.
    // Live-clearing an error once the field is fixed is useLiveErrorRefresh's job below:
    // reValidateMode only kicks in after a real submit, which trigger() on Next never is.
  });
  useLiveErrorRefresh({ schema: registrationSchema, watch, errors, setError, clearErrors });

  // A returning patient, above all one imported from the old system, mustn't get a second UHID
  // by accident: patients already registered with the primary phone are listed under it as soon
  // as it's typed, and asked about once more right before the patient is created. Skipped once
  // this registration's own patient is saved — it would only find itself.
  const queryClient = useQueryClient();
  const primaryPhoneNumber = watch('primaryPhone.number');
  const samePhoneLookup = !savedPatient && isCompletePhone(primaryPhoneNumber) ? primaryPhoneNumber.trim() : '';
  const { data: samePhonePatients = [] } = useQuery({ ...samePhonePatientsQueryOptions(samePhoneLookup), enabled: samePhoneLookup !== '' });
  // The number the receptionist already said "Register as a new patient" for — not asked again.
  const acknowledgedSamePhoneRef = useRef<string | null>(null);
  const [samePhoneCheck, setSamePhoneCheck] = useState<{ phone: string; patients: Patient[]; proceed: () => void } | null>(null);

  // Resolves true when the patient can be created now. Otherwise opens SamePhonePatientsDialog,
  // whose "Register as a new patient" runs `proceed` again with this number acknowledged.
  async function confirmNoSamePhonePatient(phone: string, proceed: () => void): Promise<boolean> {
    const number = phone.trim();
    if (savedPatient || !isCompletePhone(number) || acknowledgedSamePhoneRef.current === number) return true;
    let patients: Patient[];
    try {
      patients = await queryClient.fetchQuery(samePhonePatientsQueryOptions(number));
    } catch {
      // The lookup failed (e.g. no permission to list patients) — the API still refuses an exact
      // duplicate (same full name and phone) on its own.
      return true;
    }
    if (patients.length === 0) return true;
    setSamePhoneCheck({ phone: number, patients, proceed });
    return false;
  }

  function handleRegisterAsNewPatient() {
    if (!samePhoneCheck) return;
    acknowledgedSamePhoneRef.current = samePhoneCheck.phone;
    setSamePhoneCheck(null);
    samePhoneCheck.proceed();
  }

  // UI-only demo affordance — see additionalConsultantSchema's own doc comment for why this
  // never reaches CreatePatientRequest.
  const additionalConsultants = useFieldArray({ control, name: 'registration.additionalConsultants' });
  // The first Emergency Contact is its own always-present set of fields below
  // (emergencyContactRelationship/Name/Phone), required unless the hospital makes it optional
  // (ADR-135) — this is only for the extra ones added
  // via "Add Emergency Contact", same "primary field + optional array" split as
  // additionalConsultants above.
  const additionalEmergencyContacts = useFieldArray({ control, name: 'additionalEmergencyContacts' });
  // UI-only demo affordance — see additionalAllergySchema's own doc comment for why this
  // never reaches CreatePatientRequest.
  const additionalAllergies = useFieldArray({ control, name: 'additionalAllergies' });
  const [documents, setDocuments] = useState<StagedDocuments>(emptyStagedDocuments);
  // ID proof number is mandatory (unless the hospital says otherwise, ADR-135) but lives on `documents`, not this form's RHF-validated
  // fields (it's staged alongside the photo/ID-proof files, uploaded only after the patient
  // is created — see DocumentUploadStaging's own doc comment) — so it's gated at final submit
  // time instead (see onValidSubmit below). Kept in sync with the backend's AadhaarPattern
  // (12 digits) — without this, an invalid
  // Aadhaar number only surfaced as a server error after "Save and proceed" round-tripped,
  // unlike every other field on this tab, which validates before the request is even sent.
  const [idProofNumberError, setIdProofNumberError] = useState<string | null>(null);
  const handleDocumentsChange = (next: StagedDocuments) => {
    setDocuments(next);
    if (!idProofNumberValidationError(next, fieldRequirements.idProofNumber)) {
      setIdProofNumberError(null);
    }
  };
  // Set only if goToTab's validation step throws (e.g. malformed data left over from an
  // old draft) — without this, that failure left Next looking like it silently did nothing:
  // no tab change, no error, nothing (see goToTab below).
  const [navigationError, setNavigationError] = useState<string | null>(null);

  const [activeTab, setActiveTab] = useState<TabId>('patient-info');
  // Previous/Next (goToPreviousTab/goToTab below) set activeTab directly on this component's
  // own state, bypassing <Tabs>'s internal setValue — which is the only place that resets
  // scroll position (see tabs.tsx's own comment on that same bug for a direct tab-header
  // click). Without this, clicking Next while scrolled down a long tab (e.g. Medical
  // Information's Allergy/Mode of Arrival/Document Upload) leaves the page scrolled to that
  // same pixel offset on the new, often-shorter tab — landing past its fields entirely and
  // looking exactly like Next silently did nothing (confirmed live: the tab really does
  // change underneath, just off-screen). Runs for every activeTab change (including
  // tab-header clicks, where <Tabs> already does this too) since either source is just as
  // capable of leaving the page scrolled past the new tab's content.
  //
  // 'instant', not 'smooth': confirmed live that a 'smooth' scrollIntoView call here
  // frequently produces zero net scroll movement — the animation appears to get cancelled by
  // a layout shift immediately following the tab swap (a large block of the DOM gets replaced
  // by TabsContent's conditional render right as this runs). 'instant' isn't interruptible.
  const formTopRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    formTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
  }, [activeTab]);

  useEffect(() => {
    onDirtyChange?.(isDirty);
  }, [isDirty, onDirtyChange]);
  // Tabs the user has actually tried to leave (via Next) or a final submit attempt — a tab
  // the user hasn't reached yet shouldn't show an error dot just because its untouched
  // required fields are technically invalid.
  const [attemptedTabs, setAttemptedTabs] = useState<ReadonlySet<TabId>>(new Set());
  const activeTabIndex = TAB_ORDER.indexOf(activeTab);
  const isFirstTab = activeTabIndex === 0;
  const isLastTab = activeTabIndex === TAB_ORDER.length - 1;
  const goToPreviousTab = () => setActiveTab(TAB_ORDER[activeTabIndex - 1]);

  // Validates every tab from the current one up to (but not including) the target before
  // landing on it — covers both the Next button and clicking a tab header directly, so
  // jumping straight to "Registration Details" doesn't skip validating the tabs in between.
  // Moving backward to an already-visited tab is always allowed with no validation.
  const goToTab = async (target: TabId) => {
    setNavigationError(null);
    const targetIndex = TAB_ORDER.indexOf(target);
    if (targetIndex <= activeTabIndex) {
      setActiveTab(target);
      return;
    }
    try {
      for (let i = activeTabIndex; i < targetIndex; i++) {
        const tab = TAB_ORDER[i];
        const isTabValid = await trigger(TAB_ERROR_FIELDS[tab]);
        setAttemptedTabs((prev) => new Set(prev).add(tab));
        if (!isTabValid) {
          setActiveTab(tab);
          return;
        }
      }
      setActiveTab(target);
    } catch {
      // Without this, a thrown validation error left Next looking like it did nothing —
      // no tab change, no message, nothing — since goToNextTab's onClick doesn't await or
      // catch this promise. Surfacing something is better than the silent failure.
      setNavigationError('Something went wrong checking this step. Please try again — if it keeps happening, refresh the page.');
    }
  };
  const goToNextTab = () => goToTab(TAB_ORDER[activeTabIndex + 1]);

  // The Medical Information tab's forward action — validates the three backend-wired tabs
  // (re-checked here regardless of navigation history, since a user can return to an earlier
  // tab and edit it without that tab's fields being re-validated until an explicit trigger),
  // gates on the ID proof number the same way onValidSubmit already does, then hands off to
  // the parent page to actually persist the patient. Only advances to Registration Details on
  // success — a failure is already visible via the apiError banner.
  const handleSaveAndProceed = async () => {
    setNavigationError(null);
    try {
      for (const tab of ['patient-info', 'contact-info', 'medical-info'] as const) {
        const isTabValid = await trigger(TAB_ERROR_FIELDS[tab]);
        setAttemptedTabs((prev) => new Set(prev).add(tab));
        // The ID proof number isn't an RHF field (see idProofNumberError above), but it's on
        // this tab — check it in the same pass, so a bad Aadhaar shows up together with the
        // tab's other errors instead of only after they've all been fixed.
        const idProofError = tab === 'medical-info' ? idProofNumberValidationError(documents, fieldRequirements.idProofNumber) : null;
        if (tab === 'medical-info') setIdProofNumberError(idProofError);
        if (!isTabValid || idProofError) {
          setActiveTab(tab);
          // 'instant', not 'smooth' — see formTopRef's own tab-change effect above for why a
          // smooth scroll here gets cancelled by the layout shift from the banner mounting.
          if (idProofError) formTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
          return;
        }
      }
      // getValues() returns the raw, untransformed field values — e.g. a name typed with a
      // trailing space passes trigger() (Zod's schema trims before checking the regex) but
      // that untrimmed space would still reach the API and fail the backend's own (stricter,
      // no-trim) pattern check. Re-parsing through the same schema here gets the actual
      // trimmed values trigger() just confirmed are valid, matching what handleSubmit's own
      // callback already receives for free via react-hook-form's resolver.
      const parsed = coreSchema.safeParse(getValues());
      if (!parsed.success) {
        setNavigationError('Something went wrong checking this step. Please try again — if it keeps happening, refresh the page.');
        formTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
        return;
      }
      if (!(await confirmNoSamePhonePatient(parsed.data.primaryPhone.number, () => void handleSaveAndProceed()))) return;
      const succeeded = await onSaveAndProceed(parsed.data, documents);
      if (succeeded) {
        setActiveTab('registration-details');
      } else {
        // A failure here (validation/duplicate/server error) is surfaced via the apiError
        // banner at the very top of the form — but the user is often scrolled deep into this
        // tab (e.g. Document Upload) when they click this button, so without an explicit
        // scroll the banner renders entirely off-screen above the viewport and the click looks
        // like it silently did nothing. Every other "stay on this tab" error path in this
        // function has the same problem, so they scroll too (see above/below).
        formTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
      }
    } catch {
      setNavigationError('Something went wrong saving this patient. Please try again — if it keeps happening, refresh the page.');
      formTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
    }
  };

  // Every validation message for one tab's fields, gated the same way its red-dot indicator
  // is (attemptedTabs) — a tab the user hasn't tried to leave yet shouldn't show an error
  // summary just because its untouched required fields are technically invalid. ID proof
  // number lives outside react-hook-form's errors (see idProofNumberError above), so it's
  // folded into medical-info's list here rather than being invisible to this summary.
  const tabMessages = (tab: TabId): string[] => {
    if (!attemptedTabs.has(tab)) return [];
    const messages = tabErrorMessages(errors, TAB_ERROR_FIELDS[tab]);
    if (tab === 'medical-info' && idProofNumberError) {
      messages.push(idProofNumberError);
    }
    return messages;
  };

  const onInvalid = (invalidFields: FieldErrors<PatientRegistrationUiFormValues>) => {
    // A submit attempt validates the whole form, so every tab is now "attempted" regardless
    // of whether the user ever visited it via Next.
    setAttemptedTabs(new Set(TAB_ORDER));
    const firstErroredTab = tabWithFirstError(invalidFields);
    if (firstErroredTab) setActiveTab(firstErroredTab);
  };

  // Runs once the whole form is valid.
  const onValidSubmit = async (values: PatientRegistrationUiFormValues) => {
    const idProofError = idProofNumberValidationError(documents, fieldRequirements.idProofNumber);
    if (idProofError) {
      setActiveTab('medical-info');
      setIdProofNumberError(idProofError);
      return;
    }
    // Only matters when Registration Details was reached without "Save and proceed" — the
    // patient is then created here (see PatientRegistrationCreatePage's handleSubmit).
    if (!(await confirmNoSamePhonePatient(values.primaryPhone.number, () => void onValidSubmit(values)))) return;
    onSubmit(values, documents);
  };

  const dateOfBirth = watch('dateOfBirth');
  const detailedAge = dateOfBirth ? calculateDetailedAge(dateOfBirth) : null;

  const hasKnownAllergy = watch('hasKnownAllergy');
  const arrivalCategory = watch('arrivalSource.category');
  const patientRelativeSource = watch('arrivalSource.patientRelativeReferral.source');
  const onlineChannel = watch('arrivalSource.onlineAd.channel');
  const offlineChannel = watch('arrivalSource.offlineAd.channel');
  const encounterType = watch('registration.encounterType');
  const isIpOrEmergency = encounterType === 'IP' || encounterType === 'Emergency';
  // "Observation" is a UI-only split of "Day Care" (see ENCOUNTER_TYPES_UI) — both get the
  // same Observation type/Category/referral fields Day Care already had.
  const isDayCareOrObservation = encounterType === 'DayCare' || encounterType === 'Observation';
  const showReferralColumn = isIpOrEmergency || isDayCareOrObservation;
  const showConsultationType = hasConsultationType(encounterType);
  const registrationDepartmentId = watch('registration.departmentId');
  const registrationConsultantId = watch('registration.consultantId');
  const state = watch('state');

  // A consultant picked under the previous department is meaningless once the department
  // changes — same reasoning as DispenseCartForm resetting Batch when Product changes.
  function handleDepartmentChange(newDepartmentId: string, onChange: (value: string) => void) {
    onChange(newDepartmentId);
    setValue('registration.consultantId', '');
  }

  // State and District start on Tamil Nadu and Tirunelveli (ADR-190), looked up by name in the
  // same lists StateSelect and DistrictSelect load (shared query keys, so no extra calls). Set
  // once, only into a field still empty, and as the field's default (resetField) so the form
  // doesn't count as edited and leaving it untouched raises no unsaved-changes prompt.
  // resetField only acts on a field that's mounted, and a tab's fields mount only while it's
  // open (TabsContent renders the active tab alone), so this waits for Contact Information.
  const { data: stateOptions } = useQuery({ queryKey: ['states', 'select-list'], queryFn: () => statesApi.getStates() });
  const defaultStateId = findRecordByName(stateOptions, DEFAULT_PATIENT_STATE_NAME)?.id;
  const { data: defaultStateDistricts } = useQuery({
    queryKey: ['districts', 'select-list', defaultStateId],
    queryFn: () => statesApi.getDistricts(defaultStateId!),
    enabled: Boolean(defaultStateId),
  });
  const addressRegionDefaulted = useRef(false);
  useEffect(() => {
    if (addressRegionDefaulted.current || activeTab !== 'contact-info' || !defaultStateId || !defaultStateDistricts) return;
    addressRegionDefaulted.current = true;
    if (getValues('state')) return;
    resetField('state', { defaultValue: defaultStateId });
    const defaultDistrictId = findRecordByName(defaultStateDistricts, DEFAULT_PATIENT_DISTRICT_NAME)?.id;
    if (defaultDistrictId && !getValues('district')) resetField('district', { defaultValue: defaultDistrictId });
  }, [activeTab, defaultStateId, defaultStateDistricts, getValues, resetField]);

  // A district picked under the previous state is meaningless once the state changes —
  // same reasoning as handleDepartmentChange above.
  function handleStateChange(newState: string, onChange: (value: string) => void) {
    onChange(newState);
    setValue('district', '');
  }

  // admissionType/category/referral are only ever shown for IP/Emergency/DayCare/Observation
  // (see showReferralColumn below) — same reasoning as handleDepartmentChange above: values
  // entered under the previous encounter type are meaningless (and, for referral, can leave
  // the tab permanently invalid — registrationDetailsUiSchema's superRefine still requires
  // referral.category once `referral` is set, even after switching back to OP hides the field
  // that would fix it) once the encounter type changes.
  function handleEncounterTypeChange(newEncounterType: string, onChange: (value: string) => void) {
    onChange(newEncounterType);
    setValue('registration.admissionType', '');
    setValue('registration.category', '');
    setValue('registration.referral', undefined);
    // Only OP shows the Consultation Type pickers — don't leave a value set behind them.
    if (!hasConsultationType(newEncounterType as EncounterTypeUi)) {
      setValue('registration.consultationTypeId', '');
      additionalConsultants.fields.forEach((_, index) => setValue(`registration.additionalConsultants.${index}.consultationTypeId`, ''));
    }
  }

  // Server-side validation errors can't be mapped 1:1 to this form's field paths — the
  // submitted request is bridged/composed into the backend's narrower DTO shape by the
  // caller (see toRequest() in PatientRegistrationCreatePage), so a server field name
  // like "Registration.Department" doesn't correspond to a single form control here.
  // Surfaced as a general list instead of per-field errors.
  const generalError = navigationError ?? apiError?.message ?? null;
  const serverValidationMessages = apiError?.validationErrors?.map((issue) => issue.message) ?? [];

  // Every tab but the last has no type="submit" button (Cancel/Previous/Next are all
  // type="button") — with no default button, pressing Enter in a plain text input falls
  // back to the browser's native implicit form submission (a full page reload/navigation,
  // bypassing React entirely) instead of doing nothing or advancing the wizard. Blocking
  // Enter on <input> elements avoids that silent reload; it doesn't affect Select/Radix
  // dropdowns (which aren't <input>s and handle their own Enter key) or the real submit
  // button on the last tab (a click, not a keydown-Enter-on-input).
  const blockEnterKeySubmit = (event: React.KeyboardEvent<HTMLFormElement>) => {
    if (event.key === 'Enter' && event.target instanceof HTMLInputElement) {
      event.preventDefault();
    }
  };

  // max-w-6xl used to leave most of the page blank on anything wider than a laptop —
  // Registration Details' 5-across row (Encounter/Appointment/Department/Consultant/
  // Consultation Type) needs the room most, but every tab benefits from it. AppLayout itself
  // has no content-width cap, so this is the only thing actually constraining it.
  return (
    <div ref={formTopRef} className="flex w-full max-w-[100rem] scroll-mt-20 flex-col gap-5">
      <form
        onSubmit={handleSubmit(onValidSubmit, onInvalid)}
        onKeyDown={blockEnterKeySubmit}
        noValidate
        className="flex flex-1 flex-col gap-4"
      >
        {(generalError || serverValidationMessages.length > 0) && (
          <div role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
            {generalError && <p>{generalError}</p>}
            {serverValidationMessages.length > 0 && (
              <ul className="list-inside list-disc">
                {serverValidationMessages.map((message) => (
                  <li key={message}>{message}</li>
                ))}
              </ul>
            )}
          </div>
        )}

      <Tabs value={activeTab} onValueChange={(value) => isTabId(value) && void goToTab(value)}>
        {/* Four equal columns rather than a sideways-scrolling strip — at laptop widths with the
            sidebar open the full labels overflowed and hid the Registration Details step. Short
            labels below lg, icons only on phones; aria-label keeps the full step name. */}
        <TabsList className="grid grid-cols-4 overflow-visible">
          <TabsTrigger value="patient-info" aria-label="Patient Information" className="justify-center px-1.5 sm:px-3" hasError={attemptedTabs.has('patient-info') && TAB_ERROR_FIELDS['patient-info'].some((f) => Boolean(errors[f]))}>
            <User className="h-4 w-4 shrink-0" />
            <StepLabel short="Patient" full="Patient Information" />
          </TabsTrigger>
          <TabsTrigger value="contact-info" aria-label="Contact Information" className="justify-center px-1.5 sm:px-3" hasError={attemptedTabs.has('contact-info') && TAB_ERROR_FIELDS['contact-info'].some((f) => Boolean(errors[f]))}>
            <MapPin className="h-4 w-4 shrink-0" />
            <StepLabel short="Contact" full="Contact Information" />
          </TabsTrigger>
          <TabsTrigger
            value="medical-info" aria-label="Medical Information" className="justify-center px-1.5 sm:px-3"
            hasError={(attemptedTabs.has('medical-info') && TAB_ERROR_FIELDS['medical-info'].some((f) => Boolean(errors[f]))) || Boolean(idProofNumberError)}
          >
            <Stethoscope className="h-4 w-4 shrink-0" />
            <StepLabel short="Medical" full="Medical Information" />
          </TabsTrigger>
          <TabsTrigger
            value="registration-details" aria-label="Registration Details" className="justify-center px-1.5 sm:px-3"
            hasError={attemptedTabs.has('registration-details') && TAB_ERROR_FIELDS['registration-details'].some((f) => Boolean(errors[f]))}
          >
            <ClipboardList className="h-4 w-4 shrink-0" />
            <StepLabel short="Registration" full="Registration Details" />
          </TabsTrigger>
        </TabsList>

        <TabsContent value="patient-info" className="pt-4">
        <TabErrorSummary messages={tabMessages('patient-info')} />
        <FormSection id="demographics" title="Patient Identification & Demographics">
          <div className="flex flex-wrap gap-3">
            <Field label="Title" htmlFor="title" className="flex w-full flex-col gap-1 sm:w-28">
              <Controller
                name="title"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="title" aria-label="Title">
                      {/* Descriptive age/gender guidance shows only in the open dropdown list
                          (see titleLabel) — once selected, the trigger displays just the
                          title itself, not the guidance text, and that's also what's saved. */}
                      <SelectValue>{field.value}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      {TITLES.map((t) => (
                        <SelectItem key={t} value={t}>
                          {titleLabel(t)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
            <Field
              label="First name"
              htmlFor="firstName"
              error={errors.firstName?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="firstName" {...withNameCase(register('firstName'))} />
            </Field>
            <Field
              label={labelFor('Last name', 'lastName')}
              htmlFor="lastName"
              error={errors.lastName?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="lastName" {...withNameCase(register('lastName'))} />
            </Field>
            <Field label="Date of birth" htmlFor="dateOfBirth" error={errors.dateOfBirth?.message} className="flex w-full flex-col gap-1 sm:w-48">
              <Input id="dateOfBirth" type="date" {...dateOfBirthInputBounds()} {...register('dateOfBirth')} />
              {detailedAge && <p className="text-xs text-muted-foreground">Age: {detailedAge}</p>}
            </Field>
          </div>
          {/* Title's errors (title vs. age, title vs. gender) run a full sentence long — rendered
              across the whole row instead of inside the narrow Title column, where they wrapped
              into a tall sliver of text. */}
          {errors.title?.message && <p className="-mt-2 text-sm text-destructive">{errors.title.message}</p>}

          <div className="flex flex-wrap gap-3">
            <Field label="Gender" htmlFor="gender" error={errors.gender?.message} className="flex w-full flex-col gap-1 sm:w-36">
              <Controller
                name="gender"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="gender" aria-label="Gender">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {PATIENT_GENDERS.map((g) => (
                        <SelectItem key={g} value={g}>
                          {g}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
            <Field
              label={labelFor('Blood group', 'bloodGroup')}
              htmlFor="bloodGroup"
              error={errors.bloodGroup?.message}
              className="flex w-full flex-col gap-1 sm:w-32"
            >
              <Controller
                name="bloodGroup"
                control={control}
                render={({ field }) => (
                  <Select value={field.value || undefined} onValueChange={field.onChange}>
                    <SelectTrigger id="bloodGroup" aria-label="Blood group">
                      <SelectValue placeholder="Select" />
                    </SelectTrigger>
                    <SelectContent>
                      {BLOOD_GROUPS.map((b) => (
                        <SelectItem key={b} value={b}>
                          {bloodGroupLabel(b)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
            <Field label={labelFor('Marital status', 'maritalStatus')} htmlFor="maritalStatus" error={errors.maritalStatus?.message} className="flex w-full flex-col gap-1 sm:w-40">
              <Controller
                name="maritalStatus"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="maritalStatus" aria-label="Marital status">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {MARITAL_STATUSES.map((m) => (
                        <SelectItem key={m} value={m}>
                          {maritalStatusLabel(m)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
          </div>
        </FormSection>
        </TabsContent>

        <TabsContent value="contact-info" className="pt-4">
        <TabErrorSummary messages={tabMessages('contact-info')} />
        <FormSection id="address" title="Address">
          <div className="flex flex-wrap gap-3">
            <Field
              label={labelFor('Address line 1 (door no. & building name)', 'addressLine1')}
              htmlFor="addressLine1"
              error={errors.addressLine1?.message}
              className="flex min-w-[260px] flex-1 flex-col gap-1"
            >
              <Input id="addressLine1" {...register('addressLine1')} />
            </Field>
            <Field
              label="Address line 2 (street)"
              htmlFor="addressLine2"
              error={errors.addressLine2?.message}
              className="flex min-w-[220px] flex-1 flex-col gap-1"
            >
              <Input id="addressLine2" {...register('addressLine2')} />
            </Field>
          </div>
          <div className="flex flex-wrap gap-3">
            <Field
              label="Address line 3 (city)"
              htmlFor="addressLine3"
              error={errors.addressLine3?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="addressLine3" {...register('addressLine3')} />
            </Field>
            <Field label={labelFor('State', 'state')} htmlFor="state" error={errors.state?.message} className="flex min-w-[160px] flex-1 flex-col gap-1">
              <Controller
                name="state"
                control={control}
                render={({ field }) => (
                  <StateSelect id="state" value={field.value} onValueChange={(value) => handleStateChange(value, field.onChange)} />
                )}
              />
            </Field>
            <Field
              label={labelFor('District', 'district')}
              htmlFor="district"
              error={errors.district?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Controller
                name="district"
                control={control}
                render={({ field }) => <DistrictSelect id="district" value={field.value} onValueChange={field.onChange} stateId={state} />}
              />
            </Field>
            <Field label={labelFor('Pincode', 'pincode')} htmlFor="pincode" error={errors.pincode?.message} className="flex w-full flex-col gap-1 sm:w-32">
              <Input id="pincode" inputMode="numeric" {...register('pincode')} />
            </Field>
          </div>
        </FormSection>

        <FormSection id="contact" title="Contact Details" description="Primary phone required.">
          <div className="flex flex-wrap gap-3">
            <Field
              label="Primary phone"
              htmlFor="primaryPhoneNumber"
              error={errors.primaryPhone?.number?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="primaryPhoneNumber" {...register('primaryPhone.number')} />
            </Field>
            <Field
              label="Secondary phone (optional)"
              htmlFor="secondaryPhone"
              error={errors.secondaryPhone?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="secondaryPhone" {...register('secondaryPhone')} />
            </Field>
            <Field label="Email" htmlFor="email" error={errors.email?.message} className="flex min-w-[180px] flex-1 flex-col gap-1">
              <Input id="email" type="email" {...register('email')} />
            </Field>
            <Field label="Profession" htmlFor="profession" className="flex min-w-[160px] flex-1 flex-col gap-1">
              <Input id="profession" {...register('profession')} />
            </Field>
            {samePhonePatients.length > 0 && (
              <SamePhonePatientsNotice patients={samePhonePatients} firstName={watch('firstName')} lastName={watch('lastName')} />
            )}
          </div>
        </FormSection>

        <FormSection
          id="emergency-contact"
          title="Emergency Contact"
          description={fieldRequirements.emergencyContact ? undefined : 'Optional — but a contact you start needs both a name and a phone.'}
        >
          <div className="flex flex-wrap gap-3">
            <Field
              label="Relationship"
              htmlFor="emergencyContactRelationship"
              error={errors.emergencyContactRelationship?.message}
              className="flex w-full flex-col gap-1 sm:w-44"
            >
              <Controller
                name="emergencyContactRelationship"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="emergencyContactRelationship" aria-label="Emergency contact relationship">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {RELATIONSHIPS.map((r) => (
                        <SelectItem key={r} value={r}>
                          {humanize(r)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
            <Field
              label={labelFor('Name', 'emergencyContact')}
              htmlFor="emergencyContactName"
              error={errors.emergencyContactName?.message}
              className="flex min-w-[180px] flex-1 flex-col gap-1"
            >
              <Input id="emergencyContactName" {...register('emergencyContactName')} />
            </Field>
            <Field
              label={labelFor('Phone', 'emergencyContact')}
              htmlFor="emergencyContactPhone"
              error={errors.emergencyContactPhone?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Input id="emergencyContactPhone" {...register('emergencyContactPhone')} />
            </Field>
            {/* Reserves the same width as the additional rows' Remove button below, so
                Name/Phone line up in the same columns whether or not a row has one. */}
            <div className="h-10 w-10 flex-none" aria-hidden="true" />
          </div>

          {additionalEmergencyContacts.fields.map((field, index) => (
            <div key={field.id} className="flex flex-wrap items-end gap-3">
              <Field
                label="Relationship"
                htmlFor={`additionalEmergencyContacts.${index}.relationship`}
                error={errors.additionalEmergencyContacts?.[index]?.relationship?.message}
                className="flex w-full flex-col gap-1 sm:w-44"
              >
                <Controller
                  name={`additionalEmergencyContacts.${index}.relationship` as const}
                  control={control}
                  render={({ field: relationshipField }) => (
                    <Select value={relationshipField.value} onValueChange={relationshipField.onChange}>
                      <SelectTrigger id={`additionalEmergencyContacts.${index}.relationship`} aria-label={`Emergency contact ${index + 2} relationship`}>
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        {RELATIONSHIPS.map((r) => (
                          <SelectItem key={r} value={r}>
                            {humanize(r)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                />
              </Field>
              <Field
                label="Name"
                htmlFor={`additionalEmergencyContacts.${index}.name`}
                error={errors.additionalEmergencyContacts?.[index]?.name?.message}
                className="flex min-w-[180px] flex-1 flex-col gap-1"
              >
                <Input id={`additionalEmergencyContacts.${index}.name`} {...register(`additionalEmergencyContacts.${index}.name` as const)} />
              </Field>
              <Field
                label="Phone"
                htmlFor={`additionalEmergencyContacts.${index}.phone`}
                error={errors.additionalEmergencyContacts?.[index]?.phone?.message}
                className="flex min-w-[160px] flex-1 flex-col gap-1"
              >
                <Input id={`additionalEmergencyContacts.${index}.phone`} {...register(`additionalEmergencyContacts.${index}.phone` as const)} />
              </Field>
              <Button
                type="button"
                variant="ghost"
                size="icon"
                aria-label={`Remove emergency contact ${index + 2}`}
                onClick={() => additionalEmergencyContacts.remove(index)}
              >
                <X className="h-4 w-4" />
              </Button>
            </div>
          ))}

          {additionalEmergencyContacts.fields.length < 2 && (
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="w-fit gap-1.5"
              onClick={() => additionalEmergencyContacts.append({ relationship: 'Father', name: '', phone: '' })}
            >
              <Plus className="h-4 w-4" />
              Add Emergency Contact
            </Button>
          )}
        </FormSection>
        </TabsContent>

        <TabsContent value="medical-info" className="pt-4">
        <TabErrorSummary messages={tabMessages('medical-info')} />
        <FormSection id="allergy" title="Allergy Details">
          <div className="flex items-center gap-2">
            <input id="hasKnownAllergy" type="checkbox" className="h-4 w-4 rounded border-input" {...register('hasKnownAllergy')} />
            <label htmlFor="hasKnownAllergy" className="cursor-pointer text-sm font-normal text-foreground">
              Patient has a known allergy
            </label>
          </div>
          {hasKnownAllergy && (
            <>
            <div className="flex flex-wrap gap-3">
              <Field label="Type" htmlFor="allergyCategory" error={errors.allergyCategory?.message} className="flex w-full flex-col gap-1 sm:w-40">
                <Controller
                  name="allergyCategory"
                  control={control}
                  render={({ field }) => (
                    <Select value={field.value || undefined} onValueChange={field.onChange}>
                      <SelectTrigger id="allergyCategory" aria-label="Allergy type">
                        <SelectValue placeholder="Select type" />
                      </SelectTrigger>
                      <SelectContent>
                        {ALLERGY_CATEGORIES.map((c) => (
                          <SelectItem key={c} value={c}>
                            {c}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                />
              </Field>
              <Field
                label="Specify"
                htmlFor="allergySpecify"
                error={errors.allergySpecify?.message}
                className="flex min-w-[200px] flex-1 flex-col gap-1"
              >
                <Input id="allergySpecify" placeholder="e.g. Penicillin, Peanuts…" {...register('allergySpecify')} />
              </Field>
              <Field
                label="Severity"
                htmlFor="allergySeverity"
                error={errors.allergySeverity?.message}
                className="flex w-full flex-col gap-1 sm:w-60"
              >
                <Controller
                  name="allergySeverity"
                  control={control}
                  render={({ field }) => (
                    <Select value={field.value || undefined} onValueChange={field.onChange}>
                      <SelectTrigger id="allergySeverity" aria-label="Allergy severity">
                        <SelectValue placeholder="Select severity" />
                      </SelectTrigger>
                      <SelectContent>
                        {ALLERGY_SEVERITIES.map((s) => (
                          <SelectItem key={s} value={s}>
                            {s === 'Severe' ? 'Severe / Life-Threatening' : s}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                />
              </Field>
              {/* Reserves the same width as the additional rows' Remove button below, so
                  Type/Specify/Severity line up in the same columns whether or not a row has one. */}
              <div className="h-10 w-10 flex-none" aria-hidden="true" />
            </div>

            {additionalAllergies.fields.map((field, index) => (
              <div key={field.id} className="flex flex-wrap items-end gap-3">
                <Field
                  label="Type"
                  htmlFor={`additionalAllergies.${index}.allergyCategory`}
                  error={errors.additionalAllergies?.[index]?.allergyCategory?.message}
                  className="flex w-full flex-col gap-1 sm:w-40"
                >
                  <Controller
                    name={`additionalAllergies.${index}.allergyCategory` as const}
                    control={control}
                    render={({ field: categoryField }) => (
                      <Select value={categoryField.value || undefined} onValueChange={categoryField.onChange}>
                        <SelectTrigger id={`additionalAllergies.${index}.allergyCategory`} aria-label={`Allergy ${index + 2} type`}>
                          <SelectValue placeholder="Select type" />
                        </SelectTrigger>
                        <SelectContent>
                          {ALLERGY_CATEGORIES.map((c) => (
                            <SelectItem key={c} value={c}>
                              {c}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </Field>
                <Field
                  label="Specify"
                  htmlFor={`additionalAllergies.${index}.allergySpecify`}
                  error={errors.additionalAllergies?.[index]?.allergySpecify?.message}
                  className="flex min-w-[200px] flex-1 flex-col gap-1"
                >
                  <Input
                    id={`additionalAllergies.${index}.allergySpecify`}
                    placeholder="e.g. Penicillin, Peanuts…"
                    {...register(`additionalAllergies.${index}.allergySpecify` as const)}
                  />
                </Field>
                <Field
                  label="Severity"
                  htmlFor={`additionalAllergies.${index}.allergySeverity`}
                  error={errors.additionalAllergies?.[index]?.allergySeverity?.message}
                  className="flex w-full flex-col gap-1 sm:w-60"
                >
                  <Controller
                    name={`additionalAllergies.${index}.allergySeverity` as const}
                    control={control}
                    render={({ field: severityField }) => (
                      <Select value={severityField.value || undefined} onValueChange={severityField.onChange}>
                        <SelectTrigger id={`additionalAllergies.${index}.allergySeverity`} aria-label={`Allergy ${index + 2} severity`}>
                          <SelectValue placeholder="Select severity" />
                        </SelectTrigger>
                        <SelectContent>
                          {ALLERGY_SEVERITIES.map((s) => (
                            <SelectItem key={s} value={s}>
                              {s === 'Severe' ? 'Severe / Life-Threatening' : s}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </Field>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  aria-label={`Remove allergy ${index + 2}`}
                  onClick={() => additionalAllergies.remove(index)}
                >
                  <X className="h-4 w-4" />
                </Button>
              </div>
            ))}

            {additionalAllergies.fields.length < 3 && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="w-fit gap-1.5"
                onClick={() => additionalAllergies.append({ allergyCategory: '', allergySpecify: '', allergySeverity: '' })}
              >
                <Plus className="h-4 w-4" />
                Add another Allergy
              </Button>
            )}
            </>
          )}
        </FormSection>

        <FormSection id="mode-of-arrival" title="Mode of Arrival" description="How the patient found or was referred to the hospital.">
          <div className="flex flex-wrap gap-3">
            <Field
              label="Source"
              htmlFor="arrivalCategory"
              error={errors.arrivalSource?.category?.message}
              className="flex w-full flex-col gap-1 sm:w-56"
            >
              <Controller
                name="arrivalSource.category"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="arrivalCategory" aria-label="Mode of arrival source">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {ARRIVAL_SOURCE_CATEGORIES.map((c) => (
                        <SelectItem key={c} value={c}>
                          {humanize(c)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>

            {arrivalCategory === 'DoctorReferral' && (
              <Field
                label={labelFor('Department', 'modeOfArrivalDetail')}
                htmlFor="doctorReferralDepartment"
                error={errors.arrivalSource?.doctorReferral?.department?.message}
                className="flex min-w-[160px] flex-1 flex-col gap-1"
              >
                <Input id="doctorReferralDepartment" {...register('arrivalSource.doctorReferral.department')} />
              </Field>
            )}

            {arrivalCategory === 'PatientOrRelativeReferral' && (
              <>
                <Field
                  label={labelFor('Source', 'modeOfArrivalDetail')}
                  htmlFor="patientRelativeSource"
                  error={errors.arrivalSource?.patientRelativeReferral?.source?.message}
                  className="flex w-full flex-col gap-1 sm:w-48"
                >
                  <Controller
                    name="arrivalSource.patientRelativeReferral.source"
                    control={control}
                    render={({ field }) => (
                      <Select value={field.value} onValueChange={field.onChange}>
                        <SelectTrigger id="patientRelativeSource" aria-label="Patient or relative referral source">
                          <SelectValue placeholder="Select" />
                        </SelectTrigger>
                        <SelectContent>
                          {PATIENT_RELATIVE_REFERRAL_SOURCES.map((s) => (
                            <SelectItem key={s} value={s}>
                              {humanize(s)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </Field>
                {patientRelativeSource === 'Other' && (
                  <Field
                    label="Please specify"
                    htmlFor="patientRelativeDetails"
                    error={errors.arrivalSource?.patientRelativeReferral?.details?.message}
                    className="flex min-w-[200px] flex-1 flex-col gap-1 sm:max-w-md"
                  >
                    <Input id="patientRelativeDetails" {...register('arrivalSource.patientRelativeReferral.details')} />
                  </Field>
                )}
              </>
            )}

            {arrivalCategory === 'OnlineAdvertisement' && (
              <>
                <Field
                  label={labelFor('Channel', 'modeOfArrivalDetail')}
                  htmlFor="onlineChannel"
                  error={errors.arrivalSource?.onlineAd?.channel?.message}
                  className="flex w-full flex-col gap-1 sm:w-48"
                >
                  <Controller
                    name="arrivalSource.onlineAd.channel"
                    control={control}
                    render={({ field }) => (
                      <Select value={field.value} onValueChange={field.onChange}>
                        <SelectTrigger id="onlineChannel" aria-label="Online advertisement channel">
                          <SelectValue placeholder="Select" />
                        </SelectTrigger>
                        <SelectContent>
                          {ONLINE_AD_CHANNELS.map((c) => (
                            <SelectItem key={c} value={c}>
                              {onlineAdChannelLabel(c)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </Field>
                {onlineChannel === 'Other' && (
                  <Field
                    label="Please specify"
                    htmlFor="onlineDetails"
                    error={errors.arrivalSource?.onlineAd?.details?.message}
                    className="flex min-w-[200px] flex-1 flex-col gap-1 sm:max-w-md"
                  >
                    <Input id="onlineDetails" {...register('arrivalSource.onlineAd.details')} />
                  </Field>
                )}
              </>
            )}

            {arrivalCategory === 'OfflineAdvertisement' && (
              <>
                <Field
                  label={labelFor('Channel', 'modeOfArrivalDetail')}
                  htmlFor="offlineChannel"
                  error={errors.arrivalSource?.offlineAd?.channel?.message}
                  className="flex w-full flex-col gap-1 sm:w-56"
                >
                  <Controller
                    name="arrivalSource.offlineAd.channel"
                    control={control}
                    render={({ field }) => (
                      <Select value={field.value} onValueChange={field.onChange}>
                        <SelectTrigger id="offlineChannel" aria-label="Offline advertisement channel">
                          <SelectValue placeholder="Select" />
                        </SelectTrigger>
                        <SelectContent>
                          {OFFLINE_AD_CHANNELS.map((c) => (
                            <SelectItem key={c} value={c}>
                              {offlineAdChannelLabel(c)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </Field>
                {offlineChannel === 'Other' && (
                  <Field
                    label="Please specify"
                    htmlFor="offlineDetails"
                    error={errors.arrivalSource?.offlineAd?.details?.message}
                    className="flex min-w-[200px] flex-1 flex-col gap-1 sm:max-w-md"
                  >
                    <Input id="offlineDetails" {...register('arrivalSource.offlineAd.details')} />
                  </Field>
                )}
              </>
            )}
          </div>
        </FormSection>

        <FormSection
          id="document-upload"
          title="Document Upload"
          description={
            fieldRequirements.idProofNumber
              ? 'The patient photo and ID proof file are optional and are uploaded once the record is saved — the ID proof number is required.'
              : 'The patient photo, ID proof number and ID proof file are all optional; files are uploaded once the record is saved.'
          }
        >
          <DocumentUploadStaging value={documents} onChange={handleDocumentsChange} idProofNumberRequired={fieldRequirements.idProofNumber} />
        </FormSection>
        </TabsContent>

        <TabsContent value="registration-details" className="pt-4">
        <TabErrorSummary messages={tabMessages('registration-details')} />
        {/* "Save and proceed to Registration" (Medical Information) already created the
            patient by the time this tab is reached — reception needs that to be obvious at a
            glance, not buried in a small corner badge, since Registration Details is where
            they'll be looking next while the save itself happened a tab ago. Same
            success-tint treatment as the toast success variant (see toaster.tsx), just as a
            banner instead of a transient toast, since this should stay visible for as long as
            the tab is open, not disappear after a few seconds. */}
        {savedPatient && (
          <div className="mb-4 flex flex-col items-center gap-1 rounded-lg border border-success/30 bg-success/10 px-4 py-3 text-center">
            <div className="flex items-center gap-2">
              <CheckCircle2 className="h-5 w-5 text-success" />
              <span className="text-sm font-semibold text-foreground">Patient registered successfully</span>
            </div>
            <div className="flex items-center gap-2">
              <span className="text-xs font-medium uppercase tracking-wide text-muted-foreground">UHID</span>
              <span className="font-mono text-xl font-bold text-foreground">{savedPatient.uhid}</span>
            </div>
          </div>
        )}
        <FormSection id="registration-details" title="Registration / Encounter Details">
          <div className="flex flex-wrap gap-3">
            <Field
              label="Encounter type"
              htmlFor="encounterType"
              error={errors.registration?.encounterType?.message}
              className="flex w-full flex-col gap-1 sm:w-56"
            >
              <Controller
                name="registration.encounterType"
                control={control}
                render={({ field }) => (
                  <Select value={field.value} onValueChange={(value) => handleEncounterTypeChange(value, field.onChange)}>
                    <SelectTrigger id="encounterType" aria-label="Encounter type">
                      {/* Duration guidance shows only in the open dropdown list (see
                          encounterTypeLabel) — once selected, the trigger displays just the
                          plain name, not the guidance text. */}
                      <SelectValue>{encounterTypeShortLabel(field.value)}</SelectValue>
                    </SelectTrigger>
                    <SelectContent>
                      {ENCOUNTER_TYPES_UI.map((e) => (
                        <SelectItem key={e} value={e}>
                          {encounterTypeLabel(e)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </Field>
            {encounterType === 'OP' && (
              <Field
                label="Appointment type"
                htmlFor="appointmentType"
                error={errors.registration?.appointmentTypeId?.message}
                className="flex min-w-[160px] flex-1 flex-col gap-1"
              >
                <Controller
                  name="registration.appointmentTypeId"
                  control={control}
                  render={({ field }) => (
                    <AppointmentTypeSelect id="appointmentType" value={field.value ?? ''} onValueChange={field.onChange} />
                  )}
                />
              </Field>
            )}
            <Field
              label="Department"
              htmlFor="department"
              error={errors.registration?.departmentId?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Controller
                name="registration.departmentId"
                control={control}
                render={({ field }) => (
                  <DepartmentSelect
                    id="department"
                    value={field.value}
                    onValueChange={(value) => handleDepartmentChange(value, field.onChange)}
                  />
                )}
              />
            </Field>
            <Field
              label="Consultant"
              htmlFor="consultant"
              error={errors.registration?.consultantId?.message}
              className="flex min-w-[160px] flex-1 flex-col gap-1"
            >
              <Controller
                name="registration.consultantId"
                control={control}
                render={({ field }) => (
                  <ConsultantSelect
                    id="consultant"
                    value={field.value}
                    onValueChange={field.onChange}
                    departmentId={registrationDepartmentId}
                  />
                )}
              />
              {additionalConsultants.fields.length < 3 && (
                <Button
                  type="button"
                  variant="link"
                  size="sm"
                  className="h-auto w-fit gap-1 px-0 py-0 text-xs"
                  onClick={() => additionalConsultants.append({ departmentId: '', consultantId: '', consultationTypeId: '' })}
                >
                  <Plus className="h-3 w-3" />
                  Add another Consultant
                </Button>
              )}
            </Field>
            {showConsultationType && (
              <Field
                label="Consultation Type"
                htmlFor="consultationType"
                className="flex min-w-[220px] flex-1 flex-col gap-1"
              >
                <Controller
                  name="registration.consultationTypeId"
                  control={control}
                  render={({ field }) => (
                    <ConsultationTypeSelect
                      id="consultationType"
                      value={field.value ?? ''}
                      onValueChange={field.onChange}
                      departmentId={registrationDepartmentId}
                      consultantId={registrationConsultantId}
                    />
                  )}
                />
              </Field>
            )}
            {/* Progressive disclosure: Admission (IP/Emergency) / Observation (Day-care) type only applies beyond OP. */}
            {showReferralColumn && (
              <Field
                label={isDayCareOrObservation ? 'Observation type' : 'Admission type'}
                htmlFor="admissionType"
                error={errors.registration?.admissionType?.message}
                className="flex w-full flex-col gap-1 sm:w-40"
              >
                <Controller
                  name="registration.admissionType"
                  control={control}
                  render={({ field }) => (
                    <Select value={field.value || undefined} onValueChange={field.onChange}>
                      <SelectTrigger id="admissionType" aria-label={isDayCareOrObservation ? 'Observation type' : 'Admission type'}>
                        <SelectValue placeholder="Select" />
                      </SelectTrigger>
                      <SelectContent>
                        {ADMISSION_TYPES.map((a) => (
                          <SelectItem key={a} value={a}>
                            {a}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                />
              </Field>
            )}
            {showReferralColumn && (
              <Field label="Category" htmlFor="category" className="flex w-full flex-col gap-1 sm:w-56">
                <Input id="category" {...register('registration.category')} />
              </Field>
            )}
          </div>

          {additionalConsultants.fields.map((field, index) => (
            <AdditionalConsultantRow
              key={field.id}
              control={control}
              index={index}
              showConsultationType={showConsultationType}
              onRemove={() => additionalConsultants.remove(index)}
            />
          ))}

          {showReferralColumn && (
            <div className="flex flex-wrap gap-3 rounded-md border border-dashed border-border p-3">
              <Field
                label="Referral category"
                htmlFor="referralCategory"
                error={errors.registration?.referral?.category?.message}
                className="flex w-full flex-col gap-1 sm:w-36"
              >
                <Controller
                  name="registration.referral.category"
                  control={control}
                  render={({ field }) => (
                    <Select value={field.value} onValueChange={field.onChange}>
                      <SelectTrigger id="referralCategory" aria-label="Referral category">
                        <SelectValue placeholder="Select" />
                      </SelectTrigger>
                      <SelectContent>
                        {REFERRAL_COLUMN_CATEGORIES.map((c) => (
                          <SelectItem key={c} value={c}>
                            {c}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                />
              </Field>
              <Field
                label="Details"
                htmlFor="referralDetails"
                error={errors.registration?.referral?.details?.message}
                className="flex min-w-[160px] flex-1 flex-col gap-1 sm:max-w-md"
              >
                <Input id="referralDetails" {...register('registration.referral.details')} />
              </Field>
              <Field
                label="Contact number"
                htmlFor="referralContactNumber"
                error={errors.registration?.referral?.contactNumber?.message}
                className="flex w-full flex-col gap-1 sm:w-48"
              >
                <Input id="referralContactNumber" {...register('registration.referral.contactNumber')} />
              </Field>
            </div>
          )}
        </FormSection>
        </TabsContent>
      </Tabs>

        <div className="sticky bottom-0 z-10 -mx-4 flex flex-wrap items-center justify-between gap-3 border-t border-border bg-background/95 px-4 py-3 backdrop-blur supports-[backdrop-filter]:bg-background/80">
          <Button type="button" variant="outline" onClick={() => navigate('/patients/registration')}>
            Cancel
          </Button>
          <div className="ml-auto flex flex-wrap justify-end gap-3">
            {!isFirstTab && (
              <Button type="button" variant="outline" onClick={goToPreviousTab}>
                <ChevronLeft className="h-4 w-4" />
                Previous
              </Button>
            )}
            {!isLastTab && activeTab === 'medical-info' && (
              <Button type="button" onClick={handleSaveAndProceed} disabled={isSavingAndProceeding}>
                {isSavingAndProceeding ? 'Saving…' : 'Save and proceed to Registration'}
                <ChevronRight className="h-4 w-4" />
              </Button>
            )}
            {!isLastTab && activeTab !== 'medical-info' && (
              <Button type="button" onClick={goToNextTab}>
                Next
                <ChevronRight className="h-4 w-4" />
              </Button>
            )}
            {isLastTab && (
              <Button type="submit" disabled={isSubmitting}>
                {isSubmitting ? 'Registering…' : 'Register Patient'}
              </Button>
            )}
          </div>
        </div>
      </form>
      {samePhoneCheck && (
        <SamePhonePatientsDialog
          phone={samePhoneCheck.phone}
          patients={samePhoneCheck.patients}
          firstName={getValues('firstName')}
          lastName={getValues('lastName')}
          onRegisterNew={handleRegisterAsNewPatient}
          onCancel={() => setSamePhoneCheck(null)}
        />
      )}
    </div>
  );
}

interface AdditionalConsultantRowProps {
  control: Control<PatientRegistrationUiFormValues>;
  index: number;
  /** True only for OP — no other encounter type has a Consultation Type (see hasConsultationType). */
  showConsultationType: boolean;
  onRemove: () => void;
}

/** One "Add another Consultant" row — its own Department + Consultant pair, independent of
 * the primary one above and of every other additional row. Uses useController (the hook
 * form of Controller) rather than two <Controller>s so handleRowDepartmentChange can reach
 * both fields' onChange directly, the same "clear the child when the parent changes"
 * behavior the primary Department/Consultant pair and Ward/Bed already have elsewhere in
 * this app — just without a wrapping component to hang a handler function off of here. */
function AdditionalConsultantRow({ control, index, showConsultationType, onRemove }: AdditionalConsultantRowProps) {
  const departmentField = useController({ control, name: `registration.additionalConsultants.${index}.departmentId` as const });
  const consultantField = useController({ control, name: `registration.additionalConsultants.${index}.consultantId` as const });
  const consultationTypeField = useController({ control, name: `registration.additionalConsultants.${index}.consultationTypeId` as const });

  function handleRowDepartmentChange(value: string) {
    departmentField.field.onChange(value);
    consultantField.field.onChange('');
  }

  return (
    <div className="flex flex-wrap items-end gap-3 rounded-md border border-dashed border-border p-3">
      <Field
        label={`Department ${index + 2}`}
        htmlFor={`additional-department-${index}`}
        className="flex min-w-[160px] flex-1 flex-col gap-1"
      >
        <DepartmentSelect
          id={`additional-department-${index}`}
          value={departmentField.field.value ?? ''}
          onValueChange={handleRowDepartmentChange}
        />
      </Field>
      <Field
        label={`Consultant ${index + 2}`}
        htmlFor={`additional-consultant-${index}`}
        className="flex min-w-[160px] flex-1 flex-col gap-1"
      >
        <ConsultantSelect
          id={`additional-consultant-${index}`}
          value={consultantField.field.value ?? ''}
          onValueChange={consultantField.field.onChange}
          departmentId={departmentField.field.value || undefined}
        />
      </Field>
      {showConsultationType && (
        <Field
          label={`Consultation Type ${index + 2}`}
          htmlFor={`additional-consultation-type-${index}`}
          className="flex min-w-[220px] flex-1 flex-col gap-1"
        >
          <ConsultationTypeSelect
            id={`additional-consultation-type-${index}`}
            value={consultationTypeField.field.value ?? ''}
            onValueChange={consultationTypeField.field.onChange}
            departmentId={departmentField.field.value || undefined}
            consultantId={consultantField.field.value || undefined}
          />
        </Field>
      )}
      <Button type="button" variant="ghost" size="icon" aria-label={`Remove consultant ${index + 2}`} onClick={onRemove}>
        <X className="h-4 w-4" />
      </Button>
    </div>
  );
}
