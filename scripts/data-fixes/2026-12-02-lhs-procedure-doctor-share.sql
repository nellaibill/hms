-- =====================================================================================
-- LHS — procedures' doctor's share and running cost (ADR-169), 2026-12-02
--
-- Run against the LHS hospital database (e.g. hms_lhs) AFTER deploying the ADR-169 build and
-- running Migrate (Masters) — it needs the new doctor_charge column.
--
-- Migrate moves each procedure's one cost figure (the sheet's doctor's charge + running cost,
-- added together) into its Doctor's share, which is how the reports already counted it. This
-- script splits it as the tariff sheet's PROCEDURAL CHARGES rows do: Doctor's share = the
-- sheet's "Doctor's charges", Running cost = its "Hospital running cost". Only a procedure whose
-- price and combined cost still match the sheet is touched, so a figure changed by hand since is
-- left alone, and re-running changes nothing. Prices don't change.
--
-- Not here: the seven procedures whose doctor's charge is entered at billing (ADR-161, "Doctor's
-- charges if present to be added separately" in the sheet) — they keep only their running cost.
--
-- After it, a procedure's consultant share in OP Report and the Collection Summary is its
-- doctor's share, and the running cost is the hospital's. Bills already made keep the cost they
-- were billed with (ADR-153).
--
-- Names are matched ignoring case, spaces and punctuation. The SELECTs list the sheet rows that
-- matched no procedure, the ones left alone because their figures differ, and the result.
-- =====================================================================================

BEGIN;

CREATE TEMP TABLE sheet_procedures (name text, price numeric(10,2), doctor numeric(10,2), running numeric(10,2)) ON COMMIT DROP;
INSERT INTO sheet_procedures VALUES
        ('Dressing - Minor', 200.00, 100.00, 50.00),
        ('Dressing - Major', 500.00, 300.00, 50.00),
        ('Suture Removal with Dressing', 200.00, 100.00, 50.00),
        ('Suturing with Dressing - Minor', 500.00, 300.00, 50.00),
        ('Suturing with Dressing - Major', 1000.00, 500.00, 200.00),
        ('Debridement with Dressing - Minor', 500.00, 300.00, 50.00),
        ('Debridement with Dressing - Major', 1000.00, 500.00, 200.00),
        ('I & D with Dressing - Minor', 500.00, 300.00, 50.00),
        ('I & D with Dressing - Major', 1000.00, 500.00, 200.00),
        ('Joint / Swelling Aspiration with Dressing - Minor', 500.00, 300.00, 50.00),
        ('Joint / Swelling Aspiration with Dressing - Major', 1000.00, 500.00, 200.00),
        ('POP Application - Minor', 1500.00, 1000.00, 100.00),
        ('POP Application - Major', 2500.00, 1500.00, 200.00),
        ('POP Application - Multiple', 3000.00, 1800.00, 200.00),
        ('POP Removal - Minor', 200.00, 100.00, 50.00),
        ('POP Removal - Major', 500.00, 300.00, 50.00),
        ('K-wire(s) / Implant Removal - Minor', 500.00, 300.00, 50.00),
        ('K-wire(s) / Implant Removal - Major', 1000.00, 500.00, 200.00),
        ('Dislocation Reduction - Minor', 1000.00, 500.00, 200.00),
        ('Dislocation Reduction - Major', 1500.00, 1000.00, 100.00),
        ('Biopsy with Dressing - Minor', 1500.00, 1000.00, 100.00),
        ('Biopsy with Dressing - Major', 2500.00, 1500.00, 200.00),
        ('Cervical Cytology / Swab (PAP Smear/HPV/Hi-Vaginal Swab)', 1500.00, 1000.00, 100.00),
        ('Pipelle Sampling', 3000.00, 2500.00, 100.00),
        ('Pipelle Sampling + Endometrial / Cervical Biopsy', 5500.00, 5000.00, 100.00),
        ('Pipelle Sampling + Endometrial Biopsy + Cervical Biopsy', 6000.00, 5500.00, 100.00),
        ('Copper-T Insertion', 3000.00, 2500.00, 100.00),
        ('Copper-T Removal', 800.00, 500.00, 100.00),
        ('MIRENA Insertion + Endometrial Biopsy', 4000.00, 3500.00, 100.00),
        ('Removal of Misplaced IUCD', 1500.00, 1000.00, 100.00),
        ('Cervical Encirclage Removal', 500.00, 0.00, 100.00),
        ('Pessary Insertion', 1500.00, 1000.00, 100.00),
        ('Pessary Removal', 800.00, 500.00, 100.00),
        ('Removal of Vaginal / Cervical Foreign body', 1500.00, 1000.00, 100.00),
        ('Cervical Polypectomy', 3000.00, 2500.00, 100.00),
        ('Wart Excision', 1500.00, 1000.00, 100.00),
        ('Wart Excision with Suturing', 2500.00, 2000.00, 100.00),
        ('Foley''s Induction', 500.00, 0.00, 100.00),
        ('Check Curettage', 5500.00, 5000.00, 100.00),
        ('Colposcopic Biopsy', 6500.00, 6000.00, 100.00),
        ('Intra-Uterine Insemination (IUI)', 7000.00, 6000.00, 100.00),
        ('Double IUI', 13000.00, 10000.00, 100.00),
        ('Medical Termination of Pregnancy (MTP)', 3000.00, 2600.00, 400.00),
        ('Medical Termination of Pregnancy (MTP) for Residual Products', 500.00, 450.00, 50.00),
        ('Hysterosalphingogram (HSG)', 1500.00, 1000.00, 100.00),
        ('NST / CTG', 1500.00, 1000.00, 100.00);

UPDATE masters.diagnostic_tests t
SET doctor_charge = s.doctor,
    cost_price = s.running,
    updated_at = now()
FROM sheet_procedures s
WHERE t.is_deleted = false
  AND t.service_type = 'Procedure'
  AND t.doctor_charge_at_billing = false
  AND lower(regexp_replace(t.name, '[^A-Za-z0-9]', '', 'g')) = lower(regexp_replace(s.name, '[^A-Za-z0-9]', '', 'g'))
  AND t.price = s.price
  AND t.doctor_charge + t.cost_price = s.doctor + s.running
  AND (t.doctor_charge, t.cost_price) IS DISTINCT FROM (s.doctor, s.running);

-- Sheet rows that matched no procedure (should return no rows).
SELECT s.name AS not_found
FROM sheet_procedures s
WHERE NOT EXISTS (
          SELECT 1 FROM masters.diagnostic_tests t
          WHERE t.is_deleted = false AND t.service_type = 'Procedure'
            AND lower(regexp_replace(t.name, '[^A-Za-z0-9]', '', 'g')) = lower(regexp_replace(s.name, '[^A-Za-z0-9]', '', 'g')));

-- Procedures left alone because their price or cost differs from the sheet (should return no
-- rows; anything here is set by hand in Price List → Procedures → Edit).
SELECT t.name, t.price, s.price AS sheet_price, t.doctor_charge, t.cost_price, s.doctor AS sheet_doctor, s.running AS sheet_running
FROM masters.diagnostic_tests t
JOIN sheet_procedures s
  ON lower(regexp_replace(t.name, '[^A-Za-z0-9]', '', 'g')) = lower(regexp_replace(s.name, '[^A-Za-z0-9]', '', 'g'))
WHERE t.is_deleted = false AND t.service_type = 'Procedure'
  AND (t.doctor_charge, t.cost_price) IS DISTINCT FROM (s.doctor, s.running);

-- Every procedure with its split now.
SELECT name, price, doctor_charge AS doctor_share, cost_price AS running_cost,
       price - doctor_charge - cost_price AS profit, doctor_charge_at_billing, is_active
FROM masters.diagnostic_tests
WHERE is_deleted = false AND service_type = 'Procedure'
ORDER BY sort_order NULLS LAST, name;

COMMIT;
