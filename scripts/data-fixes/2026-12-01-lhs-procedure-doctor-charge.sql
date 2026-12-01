-- =====================================================================================
-- LHS — procedures whose doctor's charge is entered at billing (ADR-161), 2026-12-01
--
-- Run against the LHS hospital database (e.g. hms_lhs) AFTER deploying the ADR-161 build and
-- running Migrate (Masters and Billing) — it needs the new doctor_charge_at_billing column.
--
-- Turns on "Doctor's charge entered at billing" for the seven procedures the hospital asked
-- for. On the billing screen each then asks for a Doctor's charge (required, ₹0 allowed), added
-- on top of the procedure's price; all of it is the doctor's, and the Running Cost stays the
-- hospital's. Nothing else changes (prices, costs, names). Re-running gives the same result.
-- The same switch is on each procedure in Price List → Procedures → Edit.
--
-- Names are matched ignoring case, spaces and punctuation. The first SELECT lists any of the
-- seven that matched nothing; the second lists every procedure that now takes the charge.
-- =====================================================================================

BEGIN;

CREATE TEMP TABLE doctor_charge_procedures (name text) ON COMMIT DROP;
INSERT INTO doctor_charge_procedures VALUES
        ('USG Guided Nerve Blocks / Injections / Aspirations'),
        ('Ascitic Fluid Tapping'),
        ('Pleural Tapping'),
        ('Lumbar Puncture - CSF Analysis'),
        ('Nebulization'),
        ('Ryle''s Tube Insertion/Aspiration'),
        ('Intubation');

UPDATE masters.diagnostic_tests t
SET doctor_charge_at_billing = true,
    updated_at = now()
FROM doctor_charge_procedures p
WHERE t.is_deleted = false
  AND t.service_type = 'Procedure'
  AND t.doctor_charge_at_billing = false
  AND lower(regexp_replace(t.name, '[^A-Za-z0-9]', '', 'g')) = lower(regexp_replace(p.name, '[^A-Za-z0-9]', '', 'g'));

-- Any of the seven that matched no procedure (should return no rows).
SELECT p.name AS not_found
FROM doctor_charge_procedures p
WHERE NOT EXISTS (
          SELECT 1 FROM masters.diagnostic_tests t
          WHERE t.is_deleted = false AND t.service_type = 'Procedure'
            AND lower(regexp_replace(t.name, '[^A-Za-z0-9]', '', 'g')) = lower(regexp_replace(p.name, '[^A-Za-z0-9]', '', 'g')));

-- Every procedure that now takes a doctor's charge at billing (should be the seven).
SELECT name, price, cost_price AS running_cost, is_active
FROM masters.diagnostic_tests
WHERE is_deleted = false AND service_type = 'Procedure' AND doctor_charge_at_billing
ORDER BY sort_order NULLS LAST, name;

COMMIT;
