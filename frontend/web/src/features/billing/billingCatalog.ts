/**
 * Shared type definitions for Billing's Service/Consultant selection — the real data behind
 * them now comes from the Masters API (DiagnosticTest for Radiology/Laboratory/Procedure
 * services, Department/Consultant/ConsultationType for Consultation), not from static arrays
 * here. See `hooks/useDiagnosticTestServices.ts`, `hooks/useAllActiveConsultants.ts`, and
 * `components/ConsultationBillingCard.tsx`.
 */

export interface BillingService {
  id: string;
  name: string;
  price: number;
  /** Radiology only (ADR-140): other rates for the same scan, billed instead of `price`. */
  rateOptions?: { id: string; name: string; price: number }[];
  /** Radiology only: what a bedside scan adds to the price; null/undefined when not offered. */
  bedsidePrice?: number | null;
  /** Radiology only: the doctor's part of bedsidePrice (ADR-144) — the rest is the hospital's. */
  bedsideDoctorCharge?: number | null;
  /** Procedures only (ADR-161): the counter enters a doctor's charge when billing it, added on
   * top of `price` (Price List switch "Doctor's charge entered at billing"). */
  doctorChargeAtBilling?: boolean;
  /** Radiology only (ADR-196): the row asks how many are billed (e.g. 2 Digital X-ray films) and
   * charges price × quantity (Masters switch "Ask the quantity at billing"). */
  quantityAtBilling?: boolean;
}

export interface ServiceConsultant {
  id: string;
  name: string;
  /** The consultant's department — Radiology Billing lists its radiology doctors first by it
   * (ADR-239). */
  departmentId?: string | null;
}

/**
 * ADR-162: the "Others - Specify" choice at the end of the Procedure, Injection and Radiology
 * pickers — for something not in the Price List. Its row takes a typed name, the hospital's
 * running cost, a doctor's charge (procedure or scan only) and the charge, all entered at the
 * counter. It is a picker value only: the line is saved with no service id and its typed name.
 */
export const OTHERS_SERVICE_ID = '__others__';
export const OTHERS_SERVICE_LABEL = 'Others - Specify';

export function isOthersServiceId(serviceId: string | undefined): boolean {
  return serviceId === OTHERS_SERVICE_ID;
}

/** How an "Others" line reads on bills and in reports, e.g. "Others - Wound wash". */
export function othersServiceLabel(customServiceName: string): string {
  return `Others - ${customServiceName}`;
}

/** The picker's "Others - Specify" option, listed after the Price List items. */
export const othersServiceOption = { value: OTHERS_SERVICE_ID, label: OTHERS_SERVICE_LABEL, keywords: 'others specify other' };

export function getServicePrice(services: BillingService[], serviceId: string): number {
  return services.find((s) => s.id === serviceId)?.price ?? 0;
}

/**
 * A service row's charge (ADR-140): the picked rate option's price, else the service's standard
 * price, plus the bedside add-on for a bedside scan. Rate options and bedside only exist on
 * radiology services, so for any other row this is just the service's price. The bedside add-on
 * is `bedsideAmount` when the counter changed it (ADR-144), else the service's bedside price.
 * A procedure that takes a doctor's charge at billing adds `doctorCharge` on top (ADR-161).
 */
export function getServiceRowPrice(
  services: BillingService[],
  serviceId: string,
  rateOptionId?: string,
  isBedside?: boolean,
  bedsideAmount?: number,
  doctorCharge?: number | null,
): number {
  const service = services.find((s) => s.id === serviceId);
  if (!service) return 0;
  const option = rateOptionId ? service.rateOptions?.find((candidate) => candidate.id === rateOptionId) : undefined;
  const base = (option ? option.price : service.price) + (service.doctorChargeAtBilling ? (doctorCharge ?? 0) : 0);
  if (!isBedside || service.bedsidePrice == null) return base;
  return base + (bedsideAmount ?? service.bedsidePrice);
}

/**
 * The hospital's part of a service's bedside add-on (ADR-144): its bedside price less the
 * doctor's part, never below 0 — the least a bedside scan's add-on can be charged at. Null when
 * the service isn't done at the bedside. Mirrors the backend's Domain/BedsideShare.cs.
 */
export function getBedsideHospitalShare(service: Pick<BillingService, 'bedsidePrice' | 'bedsideDoctorCharge'> | undefined): number | null {
  if (service?.bedsidePrice == null) return null;
  return Math.max(service.bedsidePrice - (service.bedsideDoctorCharge ?? 0), 0);
}
