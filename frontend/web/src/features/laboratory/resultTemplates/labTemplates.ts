import type { ResultRowSpec, ResultTemplate } from './types';

/**
 * Every in-house lab test's result lines (ADR-209): label, unit, decimals, pick list, usual value
 * and built-in reference range, as in the lab's own Word reports and the review sheet sent on
 * 6 Dec 2026 ("LHS Lab Result Templates - review 2026-12-06"). A range the lab saves on Laboratory
 * Workflow → Reference Ranges replaces the built-in one (ADR-208). Billed test names are the LHS
 * Masters names (case and spacing ignored). A line has one key everywhere: in a profile billed
 * as one test (ANC, Fever…) it is the same line, with the same saved range, as in its own section.
 *
 * Generated from the review sheet's catalog; edit the data here directly from now on.
 */

// Beta HCG, DHEA-S and AMH have no built-in range: theirs depend on pregnancy week, age and sex
// as the lab's kit insert gives them, so the lab sets them on Reference Ranges.
const LINES = {
  hb: { key: 'hb', label: 'Haemoglobin', unit: 'g/dl', decimals: 1, defaultRange: { text: 'M 13.0 - 17.0; F 12.0 - 15.0' } },
  wbc: { key: 'wbc', label: 'Total WBC Count', unit: 'cells/cumm', decimals: 0, defaultRange: { all: { low: '4000', high: '11000' } } },
  polymorphs: { key: 'polymorphs', label: 'Polymorphs', unit: '%', decimals: 1, defaultRange: { all: { low: '40', high: '75' } } },
  lymphocytes: { key: 'lymphocytes', label: 'Lymphocytes', unit: '%', decimals: 1, defaultRange: { all: { low: '20', high: '40' } } },
  eosinophils: { key: 'eosinophils', label: 'Eosinophils', unit: '%', decimals: 1, defaultRange: { all: { low: '1', high: '6' } } },
  monocytes: { key: 'monocytes', label: 'Monocytes', unit: '%', decimals: 1, defaultRange: { all: { low: '2', high: '10' } } },
  basophils: { key: 'basophils', label: 'Basophils', unit: '%', decimals: 1, defaultRange: { all: { low: '0', high: '1' } } },
  rbc: { key: 'rbc', label: 'RBC Count', unit: 'million cells/cumm', decimals: 2, defaultRange: { text: 'M 4.5 - 5.5; F 3.8 - 4.8' } },
  pcv: { key: 'pcv', label: 'Packed Cell Volume (PCV)', unit: '%', decimals: 1, defaultRange: { text: 'M 40 - 50; F 36 - 46' } },
  mcv: { key: 'mcv', label: 'MCV', unit: 'fL', decimals: 1, defaultRange: { all: { low: '83', high: '101' } } },
  mch: { key: 'mch', label: 'MCH', unit: 'pg', decimals: 1, defaultRange: { all: { low: '27', high: '32' } } },
  mchc: { key: 'mchc', label: 'MCHC', unit: 'g/dl', decimals: 1, defaultRange: { all: { low: '31.5', high: '34.5' } } },
  rdw_cv: { key: 'rdw_cv', label: 'RDW-CV', unit: '%', decimals: 1, defaultRange: { all: { low: '11.6', high: '14.0' } } },
  platelets: { key: 'platelets', label: 'Platelet Count', unit: 'lakhs cells/cumm', decimals: 2, defaultRange: { all: { low: '1.5', high: '4.5' } } },
  mpv: { key: 'mpv', label: 'MPV', unit: 'fL', decimals: 1, defaultRange: { all: { low: '7.5', high: '11.5' } } },
  pdw: { key: 'pdw', label: 'PDW', unit: 'fL', decimals: 1, defaultRange: { all: { low: '9.0', high: '17.0' } } },
  pct: { key: 'pct', label: 'PCT (Plateletcrit)', unit: '%', decimals: 2, defaultRange: { all: { low: '0.19', high: '0.39' } } },
  esr_half_hour: { key: 'esr_half_hour', label: 'ESR – ½ hour', unit: 'mm', decimals: 0, defaultRange: {} },
  esr_1_hour: { key: 'esr_1_hour', label: 'ESR – 1 hour', unit: 'mm', decimals: 0, defaultRange: { text: 'M 0 - 10; F 0 - 20' } },
  blood_group: { key: 'blood_group', label: 'Blood Group', unit: null, decimals: 0, kind: 'choice', choices: ['A', 'B', 'AB', 'O'], defaultRange: {} },
  rh_typing: { key: 'rh_typing', label: 'Rh Typing', unit: null, decimals: 0, kind: 'choice', choices: ['Positive', 'Negative'], defaultRange: {} },
  mantoux_induration: { key: 'mantoux_induration', label: 'Induration', unit: 'mm', decimals: 0, defaultRange: { text: '< 5 mm Negative; 5 - 9 mm Doubtful; ≥ 10 mm Positive' } },
  mantoux_read_after: { key: 'mantoux_read_after', label: 'Read after', unit: null, decimals: 0, kind: 'choice', choices: ['48 hours', '72 hours'], defaultValue: '72 hours', defaultRange: {} },
  mantoux_result: { key: 'mantoux_result', label: 'Result', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Doubtful', 'Positive'], defaultRange: {} },
  cbg: { key: 'cbg', label: 'Capillary Blood Glucose (CBG)', unit: 'mg/dl', decimals: 0, defaultRange: { all: { low: '70', high: '140' } } },
  rbs: { key: 'rbs', label: 'Blood Glucose (Random)', unit: 'mg/dl', decimals: 1, defaultRange: { all: { low: '70', high: '140' } } },
  fbs: { key: 'fbs', label: 'Blood Glucose (Fasting)', unit: 'mg/dl', decimals: 1, defaultRange: { all: { low: '70', high: '100' } } },
  ppbs: { key: 'ppbs', label: 'Blood Glucose (Post Prandial, 2 hr)', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '140' }, text: '< 140' } },
  hba1c: { key: 'hba1c', label: 'HbA1c', unit: '%', decimals: 1, defaultRange: { all: { low: '4.5', high: '6.5' } } },
  gct_glucose_given: { key: 'gct_glucose_given', label: 'Glucose given', unit: null, decimals: 0, kind: 'text', defaultValue: '75 g', defaultRange: {} },
  gct_2_hour_blood_glucose: { key: 'gct_2_hour_blood_glucose', label: '2 hour Blood Glucose', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '140' }, text: '< 140' } },
  gct_2_hour_urine_glucose: { key: 'gct_2_hour_urine_glucose', label: '2 hour Urine Glucose', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: {} },
  gtt_glucose_given: { key: 'gtt_glucose_given', label: 'Glucose given', unit: null, decimals: 0, kind: 'choice', choices: ['75 g', '100 g'], defaultValue: '100 g', defaultRange: {} },
  gtt_fasting_blood_glucose: { key: 'gtt_fasting_blood_glucose', label: 'Fasting – Blood Glucose', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '95' }, text: '< 95' } },
  gtt_fasting_urine_glucose: { key: 'gtt_fasting_urine_glucose', label: 'Fasting – Urine Glucose', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: {} },
  gtt_1_hour_blood_glucose: { key: 'gtt_1_hour_blood_glucose', label: '1 hour – Blood Glucose', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '180' }, text: '< 180' } },
  gtt_1_hour_urine_glucose: { key: 'gtt_1_hour_urine_glucose', label: '1 hour – Urine Glucose', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: {} },
  gtt_2_hour_blood_glucose: { key: 'gtt_2_hour_blood_glucose', label: '2 hour – Blood Glucose', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '155' }, text: '< 155' } },
  gtt_2_hour_urine_glucose: { key: 'gtt_2_hour_urine_glucose', label: '2 hour – Urine Glucose', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: {} },
  gtt_3_hour_blood_glucose: { key: 'gtt_3_hour_blood_glucose', label: '3 hour – Blood Glucose', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '140' }, text: '< 140' } },
  gtt_3_hour_urine_glucose: { key: 'gtt_3_hour_urine_glucose', label: '3 hour – Urine Glucose', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: {} },
  urea: { key: 'urea', label: 'Blood Urea', unit: 'mg/dl', decimals: 1, defaultRange: { all: { low: '10', high: '50' } } },
  creatinine: { key: 'creatinine', label: 'Serum Creatinine', unit: 'mg/dl', decimals: 2, defaultRange: { all: { low: '0.3', high: '1.4' } } },
  uric_acid: { key: 'uric_acid', label: 'Serum Uric Acid', unit: 'mg/dl', decimals: 2, defaultRange: { text: 'M 3.5 - 7.2; F 2.6 - 6.0' } },
  calcium: { key: 'calcium', label: 'Serum Calcium', unit: 'mg/dl', decimals: 1, defaultRange: { all: { low: '8.5', high: '10.5' } } },
  ldh: { key: 'ldh', label: 'Serum LDH', unit: 'U/L', decimals: 0, defaultRange: { all: { low: '140', high: '280' } } },
  serum_amylase: { key: 'serum_amylase', label: 'Serum Amylase', unit: 'U/L', decimals: 0, defaultRange: { all: { low: '25', high: '125' } } },
  serum_lipase: { key: 'serum_lipase', label: 'Serum Lipase', unit: 'U/L', decimals: 0, defaultRange: { all: { low: '13', high: '60' } } },
  crp: { key: 'crp', label: 'C-Reactive Protein (CRP)', unit: 'mg/L', decimals: 1, defaultRange: { all: { high: '5' } } },
  ra_factor: { key: 'ra_factor', label: 'RA Factor', unit: 'IU/ml', decimals: 1, defaultRange: { all: { high: '20' } } },
  aso_titre: { key: 'aso_titre', label: 'ASO Titre', unit: 'IU/ml', decimals: 0, defaultRange: { all: { high: '200' }, text: '< 200' } },
  iron: { key: 'iron', label: 'Serum Iron', unit: 'µg/dl', decimals: 0, defaultRange: { text: 'M 65 - 175; F 50 - 170' } },
  tibc: { key: 'tibc', label: 'Total Iron Binding Capacity (TIBC)', unit: 'µg/dl', decimals: 0, defaultRange: { all: { low: '250', high: '450' } } },
  tsat: { key: 'tsat', label: 'Transferrin Saturation', unit: '%', decimals: 1, defaultRange: { all: { low: '20', high: '50' } }, calc: { inputs: ['iron', 'tibc'], compute: (v) => (v.tibc > 0 ? (v.iron / v.tibc) * 100 : null), formula: 'Iron ÷ TIBC × 100' } },
  tbil: { key: 'tbil', label: 'Total Bilirubin', unit: 'mg/dl', decimals: 2, defaultRange: { all: { low: '0.2', high: '1.2' } } },
  dbil: { key: 'dbil', label: 'Direct Bilirubin', unit: 'mg/dl', decimals: 2, defaultRange: { all: { low: '0.0', high: '0.3' } } },
  ibil: { key: 'ibil', label: 'Indirect Bilirubin', unit: 'mg/dl', decimals: 2, defaultRange: { all: { low: '0.2', high: '0.9' } }, calc: { inputs: ['tbil', 'dbil'], compute: (v) => v.tbil - v.dbil, formula: 'Total − Direct' } },
  sgot: { key: 'sgot', label: 'SGOT (AST)', unit: 'U/L', decimals: 1, defaultRange: { all: { low: '5', high: '40' } } },
  sgpt: { key: 'sgpt', label: 'SGPT (ALT)', unit: 'U/L', decimals: 1, defaultRange: { all: { low: '5', high: '40' } } },
  alp: { key: 'alp', label: 'Alkaline Phosphatase', unit: 'U/L', decimals: 1, defaultRange: { text: 'M 40 - 129; F 35 - 104; Child (1 - 15 yrs) 100 - 400' } },
  tp: { key: 'tp', label: 'Total Protein', unit: 'g/dl', decimals: 2, defaultRange: { all: { low: '6.0', high: '8.3' } } },
  alb: { key: 'alb', label: 'Albumin', unit: 'g/dl', decimals: 2, defaultRange: { all: { low: '3.5', high: '5.2' } } },
  glob: { key: 'glob', label: 'Globulin', unit: 'g/dl', decimals: 2, defaultRange: { all: { low: '2.0', high: '3.5' } }, calc: { inputs: ['tp', 'alb'], compute: (v) => v.tp - v.alb, formula: 'Total Protein − Albumin' } },
  agr: { key: 'agr', label: 'A/G Ratio', unit: null, decimals: 2, defaultRange: { all: { low: '1.0', high: '2.2' } }, calc: { inputs: ['alb', 'glob'], compute: (v) => (v.glob > 0 ? v.alb / v.glob : null), formula: 'Albumin ÷ Globulin' } },
  tc: { key: 'tc', label: 'Total Cholesterol', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '200' }, text: 'Desirable < 200; Borderline 200 - 239; High ≥ 240' } },
  tg: { key: 'tg', label: 'Triglycerides', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '150' }, text: 'Normal < 150; Borderline 150 - 199; High 200 - 499; Very high ≥ 500' } },
  hdl: { key: 'hdl', label: 'HDL Cholesterol', unit: 'mg/dl', decimals: 1, defaultRange: { all: { low: '40' }, text: 'M > 40; F > 50' } },
  ldl: { key: 'ldl', label: 'LDL Cholesterol', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '100' }, text: 'Optimal < 100; Near optimal 100 - 129; Borderline 130 - 159; High ≥ 160' }, calc: { inputs: ['tc', 'hdl', 'tg'], compute: (v) => (v.tg <= 400 ? v.tc - v.hdl - v.tg / 5 : null), formula: 'Cholesterol − HDL − VLDL (TG up to 400)' } },
  vldl: { key: 'vldl', label: 'VLDL Cholesterol', unit: 'mg/dl', decimals: 1, defaultRange: { all: { high: '30' } }, calc: { inputs: ['tg'], compute: (v) => v.tg / 5, formula: 'Triglycerides ÷ 5' } },
  tc_hdl_ratio: { key: 'tc_hdl_ratio', label: 'Total Cholesterol / HDL Ratio', unit: null, decimals: 1, defaultRange: { all: { high: '5.0' }, text: '< 5.0' }, calc: { inputs: ['tc', 'hdl'], compute: (v) => (v.hdl > 0 ? v.tc / v.hdl : null), formula: 'Cholesterol ÷ HDL' } },
  sodium: { key: 'sodium', label: 'Sodium', unit: 'mmol/L', decimals: 0, defaultRange: { all: { low: '135', high: '145' } } },
  potassium: { key: 'potassium', label: 'Potassium', unit: 'mmol/L', decimals: 1, defaultRange: { all: { low: '3.5', high: '5.3' } } },
  chloride: { key: 'chloride', label: 'Chloride', unit: 'mmol/L', decimals: 0, defaultRange: { all: { low: '96', high: '106' } } },
  bicarbonate: { key: 'bicarbonate', label: 'Bicarbonate', unit: 'mmol/L', decimals: 0, defaultRange: { all: { low: '20', high: '26' } } },
  pt_test: { key: 'pt_test', label: 'PT – Test', unit: 'sec', decimals: 1, defaultRange: { all: { low: '11', high: '16' } } },
  pt_control: { key: 'pt_control', label: 'PT – Control', unit: 'sec', decimals: 1, defaultRange: {} },
  isi: { key: 'isi', label: 'ISI', unit: null, decimals: 2, placeholder: 'e.g. 1.00', defaultRange: {} },
  inr: { key: 'inr', label: 'INR', unit: null, decimals: 2, defaultRange: { all: { low: '0.8', high: '1.2' } }, calc: { inputs: ['pt_test', 'pt_control', 'isi'], compute: (v) => (v.pt_control > 0 ? (v.pt_test / v.pt_control) ** v.isi : null), formula: '(PT Test ÷ Control) ^ ISI' } },
  aptt_test: { key: 'aptt_test', label: 'APTT – Test', unit: 'sec', decimals: 1, defaultRange: { all: { low: '25', high: '35' } } },
  aptt_control: { key: 'aptt_control', label: 'APTT – Control', unit: 'sec', decimals: 1, defaultRange: {} },
  bt: { key: 'bt', label: 'Bleeding Time', unit: 'min, sec', decimals: 0, kind: 'text', placeholder: 'e.g. 2 min 10 sec', defaultRange: { text: '1 - 5 min' } },
  ct: { key: 'ct', label: 'Clotting Time', unit: 'min, sec', decimals: 0, kind: 'text', placeholder: 'e.g. 3 min 50 sec', defaultRange: { text: '2 - 8 min' } },
  t3: { key: 't3', label: 'T3 (Total)', unit: 'ng/ml', decimals: 2, defaultRange: { all: { low: '0.8', high: '2.0' } } },
  t4: { key: 't4', label: 'T4 (Total)', unit: 'µg/dl', decimals: 2, defaultRange: { all: { low: '5.1', high: '14.1' } } },
  tsh: { key: 'tsh', label: 'TSH', unit: 'µIU/ml', decimals: 2, defaultRange: { all: { low: '0.30', high: '4.50' } } },
  free_t3: { key: 'free_t3', label: 'Free T3', unit: 'pg/ml', decimals: 2, defaultRange: { all: { low: '2.00', high: '4.20' } } },
  free_t4: { key: 'free_t4', label: 'Free T4', unit: 'ng/dl', decimals: 2, defaultRange: { all: { low: '0.89', high: '1.72' } } },
  anti_tpo: { key: 'anti_tpo', label: 'Anti TPO', unit: 'IU/ml', decimals: 1, defaultRange: { all: { high: '34' }, text: '< 34' } },
  beta_hcg: { key: 'beta_hcg', label: 'Beta HCG', unit: 'mIU/ml', decimals: 1, defaultRange: {} },
  lh: { key: 'lh', label: 'LH', unit: 'mIU/ml', decimals: 2, defaultRange: { text: 'F: Follicular 2.4 - 12.6; Mid-cycle 14.0 - 95.6; Luteal 1.0 - 11.4; Post-menopause 7.7 - 58.5. M: 1.7 - 8.6' } },
  fsh: { key: 'fsh', label: 'FSH', unit: 'mIU/ml', decimals: 2, defaultRange: { text: 'F: Follicular 3.5 - 12.5; Mid-cycle 4.7 - 21.5; Luteal 1.7 - 7.7; Post-menopause 25.8 - 134.8. M: 1.5 - 12.4' } },
  e2: { key: 'e2', label: 'Estradiol (E2)', unit: 'pg/ml', decimals: 1, defaultRange: { text: 'F: Follicular 12.5 - 166; Mid-cycle 85.8 - 498; Luteal 43.8 - 211; Post-menopause < 54.7. M: 25.8 - 60.7' } },
  fe3: { key: 'fe3', label: 'FE3', unit: null, decimals: 0, defaultRange: {} },
  progesterone: { key: 'progesterone', label: 'Progesterone', unit: 'ng/ml', decimals: 2, defaultRange: { text: 'F: Follicular 0.2 - 1.5; Luteal 1.7 - 27.0; Post-menopause < 0.8. M: 0.2 - 1.4' } },
  progesterone_17_oh: { key: 'progesterone_17_oh', label: '17-OH Progesterone', unit: 'ng/ml', decimals: 2, defaultRange: {} },
  total_testosterone: { key: 'total_testosterone', label: 'Total Testosterone', unit: 'ng/dl', decimals: 1, defaultRange: { text: 'M 249 - 836; F 8.4 - 48.1' } },
  dheas: { key: 'dheas', label: 'DHEA-S', unit: 'µg/dl', decimals: 1, defaultRange: {} },
  amh: { key: 'amh', label: 'AMH', unit: 'ng/ml', decimals: 2, defaultRange: {} },
  prolactin: { key: 'prolactin', label: 'Prolactin', unit: 'ng/ml', decimals: 1, defaultRange: { text: 'M 4.0 - 15.2; F (not pregnant) 4.8 - 23.3' } },
  vitamin_d: { key: 'vitamin_d', label: '25-OH Vitamin D', unit: 'ng/ml', decimals: 1, defaultRange: { all: { low: '30', high: '100' }, text: 'Deficient < 20; Insufficient 20 - 29; Sufficient 30 - 100; Toxic > 100' } },
  vitamin_b12: { key: 'vitamin_b12', label: 'Vitamin B12', unit: 'pg/ml', decimals: 0, defaultRange: { all: { low: '211', high: '911' } } },
  ferritin: { key: 'ferritin', label: 'Serum Ferritin', unit: 'ng/ml', decimals: 1, defaultRange: { all: { low: '7.0', high: '425.0' } } },
  d_dimer: { key: 'd_dimer', label: 'D-Dimer', unit: 'µg/ml', decimals: 2, defaultRange: { all: { high: '0.5' }, text: '< 0.5' } },
  anti_ccp: { key: 'anti_ccp', label: 'Anti-CCP', unit: 'U/ml', decimals: 1, defaultRange: { all: { high: '17' }, text: '< 17' } },
  hiv: { key: 'hiv', label: 'HIV I & II', unit: null, decimals: 0, kind: 'choice', choices: ['Non-Reactive', 'Reactive'], defaultRange: { text: 'Non-Reactive' } },
  hbsag: { key: 'hbsag', label: 'HBsAg', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultRange: { text: 'Negative' } },
  hcv: { key: 'hcv', label: 'HCV', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultRange: { text: 'Negative' } },
  vdrl: { key: 'vdrl', label: 'VDRL', unit: null, decimals: 0, kind: 'choice', choices: ['Non-Reactive', 'Reactive'], defaultRange: { text: 'Non-Reactive' } },
  dengue_ns1_antigen: { key: 'dengue_ns1_antigen', label: 'Dengue NS1 Antigen', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultRange: { text: 'Negative' } },
  dengue_igm_antibody: { key: 'dengue_igm_antibody', label: 'Dengue IgM Antibody', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultRange: { text: 'Negative' } },
  dengue_igg_antibody: { key: 'dengue_igg_antibody', label: 'Dengue IgG Antibody', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultRange: { text: 'Negative' } },
  urine_albumin: { key: 'urine_albumin', label: 'Urine Albumin', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: { text: 'Nil' } },
  urine_sugar: { key: 'urine_sugar', label: 'Urine Sugar', unit: null, decimals: 0, kind: 'choice', choices: ['Nil', 'Trace', 'Present (+)', 'Present (++)', 'Present (+++)', 'Present (++++)'], defaultValue: 'Nil', defaultRange: { text: 'Nil' } },
  urine_acetone: { key: 'urine_acetone', label: 'Acetone', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  bile_salt: { key: 'bile_salt', label: 'Bile Salt', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  bile_pigment: { key: 'bile_pigment', label: 'Bile Pigment', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  urine_urobilinogen: { key: 'urine_urobilinogen', label: 'Urobilinogen', unit: null, decimals: 0, kind: 'choice', choices: ['Normal', 'Increased'], defaultValue: 'Normal', defaultRange: { text: 'Normal' } },
  urine_ph: { key: 'urine_ph', label: 'pH', unit: null, decimals: 1, defaultRange: { all: { low: '4.5', high: '8.0' } } },
  urine_specific_gravity: { key: 'urine_specific_gravity', label: 'Specific Gravity', unit: null, decimals: 3, defaultRange: { all: { low: '1.005', high: '1.030' } } },
  urine_nitrite: { key: 'urine_nitrite', label: 'Nitrite', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  urine_leucocyte_esterase: { key: 'urine_leucocyte_esterase', label: 'Leucocyte Esterase', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Trace', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  urine_pus_cells: { key: 'urine_pus_cells', label: 'Pus cells', unit: '/Hpf', decimals: 0, kind: 'choice', choices: ['Nil', '0 – 1', '1 – 2', '2 – 4', '3 – 5', '4 – 6', '6 – 8', '8 – 10', '10 – 12', '15 – 20', 'Plenty', 'Field full'], defaultRange: { all: { low: '0', high: '5' } } },
  urine_epithelial_cells: { key: 'urine_epithelial_cells', label: 'Epithelial cells', unit: '/Hpf', decimals: 0, kind: 'choice', choices: ['Nil', '0 – 1', '1 – 2', '2 – 4', '3 – 5', '4 – 6', '6 – 8', '8 – 10', '10 – 12', '15 – 20', 'Plenty', 'Field full'], defaultRange: {} },
  urine_rbcs: { key: 'urine_rbcs', label: 'RBCs', unit: '/Hpf', decimals: 0, kind: 'choice', choices: ["No RBC's seen", '0 – 1', '1 – 2', '2 – 4', '3 – 5', 'Plenty'], defaultValue: "No RBC's seen", defaultRange: { text: "No RBC's seen" } },
  urine_casts: { key: 'urine_casts', label: 'Casts', unit: null, decimals: 0, kind: 'choice', choices: ['No casts seen', 'Hyaline casts seen', 'Granular casts seen', 'RBC casts seen', 'Pus cell casts seen'], defaultValue: 'No casts seen', defaultRange: { text: 'No casts seen' } },
  urine_crystals: { key: 'urine_crystals', label: 'Crystals', unit: null, decimals: 0, kind: 'choice', choices: ['No crystals seen', 'Calcium oxalate crystals seen', 'Uric acid crystals seen', 'Triple phosphate crystals seen', 'Amorphous deposits seen'], defaultValue: 'No crystals seen', defaultRange: { text: 'No crystals seen' } },
  urine_bacteria: { key: 'urine_bacteria', label: 'Bacteria', unit: null, decimals: 0, kind: 'choice', choices: ['Not seen', 'Seen'], defaultValue: 'Not seen', defaultRange: {} },
  urine_others: { key: 'urine_others', label: 'Others', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  upt: { key: 'upt', label: 'Urine Pregnancy Test', unit: null, decimals: 0, kind: 'choice', choices: ['Positive', 'Negative'], defaultRange: {} },
  stool_occult_blood: { key: 'stool_occult_blood', label: 'Occult Blood', unit: null, decimals: 0, kind: 'choice', choices: ['Negative', 'Positive'], defaultValue: 'Negative', defaultRange: { text: 'Negative' } },
  stool_ova: { key: 'stool_ova', label: 'Ova', unit: null, decimals: 0, kind: 'choice', choices: ['No Ova', 'Ova of Roundworm seen', 'Ova of Hookworm seen', 'Ova of Whipworm seen', 'Other (type)'], defaultValue: 'No Ova', defaultRange: { text: 'No Ova' } },
  stool_cyst: { key: 'stool_cyst', label: 'Cyst', unit: null, decimals: 0, kind: 'choice', choices: ['No Cyst', 'Cyst of E. histolytica seen', 'Cyst of Giardia seen'], defaultValue: 'No Cyst', defaultRange: { text: 'No Cyst' } },
  stool_pus_cells: { key: 'stool_pus_cells', label: 'Pus cells', unit: '/Hpf', decimals: 0, kind: 'choice', choices: ['Nil', '0 – 1', '1 – 2', '2 – 4', '3 – 5', '4 – 6', '6 – 8', '8 – 10', '10 – 12', '15 – 20', 'Plenty', 'Field full'], defaultRange: {} },
  stool_rbc: { key: 'stool_rbc', label: 'RBC', unit: null, decimals: 0, kind: 'choice', choices: ['No RBC', '0 – 1', '1 – 2', '2 – 4', 'Plenty'], defaultValue: 'No RBC', defaultRange: { text: 'No RBC' } },
  stool_amoeba: { key: 'stool_amoeba', label: 'Amoeba', unit: null, decimals: 0, kind: 'choice', choices: ['No Amoeba', 'Trophozoites of E. histolytica seen'], defaultValue: 'No Amoeba', defaultRange: { text: 'No Amoeba' } },
  stool_giardia: { key: 'stool_giardia', label: 'Giardia', unit: null, decimals: 0, kind: 'choice', choices: ['No Giardia', 'Giardia seen'], defaultValue: 'No Giardia', defaultRange: { text: 'No Giardia' } },
  semen_abstinence: { key: 'semen_abstinence', label: 'Abstinence', unit: 'days', decimals: 0, defaultRange: { all: { low: '2', high: '7' } } },
  semen_colour: { key: 'semen_colour', label: 'Colour', unit: null, decimals: 0, kind: 'choice', choices: ['Greyish White', 'White', 'Yellowish', 'Brownish', 'Reddish'], defaultValue: 'Greyish White', defaultRange: {} },
  semen_volume: { key: 'semen_volume', label: 'Volume', unit: 'ml', decimals: 1, defaultRange: { all: { low: '1.4' }, text: '≥ 1.4' } },
  semen_reaction: { key: 'semen_reaction', label: 'Reaction', unit: null, decimals: 0, kind: 'choice', choices: ['Alkaline', 'Acidic'], defaultValue: 'Alkaline', defaultRange: { text: 'Alkaline' } },
  semen_viscosity: { key: 'semen_viscosity', label: 'Viscosity', unit: null, decimals: 0, kind: 'choice', choices: ['Normal', 'Increased'], defaultValue: 'Normal', defaultRange: { text: 'Normal' } },
  semen_liquefaction_time: { key: 'semen_liquefaction_time', label: 'Liquefaction Time', unit: 'minutes', decimals: 0, defaultRange: { all: { high: '60' }, text: '< 60' } },
  motility_total: { key: 'motility_total', label: 'Motility (total)', unit: '%', decimals: 0, defaultRange: { all: { low: '42' }, text: '≥ 42' }, calc: { inputs: ['motile_active', 'motile_sluggish'], compute: (v) => v.motile_active + v.motile_sluggish, formula: 'Active + Sluggish' } },
  motile_active: { key: 'motile_active', label: 'Actively Motile', unit: '%', decimals: 0, defaultRange: { all: { low: '30' }, text: '≥ 30' } },
  motile_sluggish: { key: 'motile_sluggish', label: 'Sluggish Motile', unit: '%', decimals: 0, defaultRange: {} },
  motile_non: { key: 'motile_non', label: 'Non-Motile', unit: '%', decimals: 0, defaultRange: {} },
  semen_total_sperm_count: { key: 'semen_total_sperm_count', label: 'Total Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: { all: { low: '16' }, text: '≥ 16' } },
  semen_normal_forms_morphology: { key: 'semen_normal_forms_morphology', label: 'Normal forms (morphology)', unit: '%', decimals: 0, defaultRange: { all: { low: '4' }, text: '≥ 4' } },
  semen_others: { key: 'semen_others', label: 'Others', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  semen_remarks: { key: 'semen_remarks', label: 'Remarks', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  iui_volume: { key: 'iui_volume', label: 'Volume', unit: 'ml', decimals: 1, defaultRange: {} },
  iui_pre_wash_sperm_count: { key: 'iui_pre_wash_sperm_count', label: 'Pre-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  iui_pre_wash_motility: { key: 'iui_pre_wash_motility', label: 'Pre-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  iui_post_wash_sperm_count: { key: 'iui_post_wash_sperm_count', label: 'Post-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  iui_post_wash_motility: { key: 'iui_post_wash_motility', label: 'Post-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  iui_remarks: { key: 'iui_remarks', label: 'Remarks', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  double_iui_1_volume: { key: 'double_iui_1_volume', label: 'Sample 1 – Volume', unit: 'ml', decimals: 1, defaultRange: {} },
  double_iui_1_pre_wash_sperm_count: { key: 'double_iui_1_pre_wash_sperm_count', label: 'Sample 1 – Pre-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  double_iui_1_pre_wash_motility: { key: 'double_iui_1_pre_wash_motility', label: 'Sample 1 – Pre-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  double_iui_1_post_wash_sperm_count: { key: 'double_iui_1_post_wash_sperm_count', label: 'Sample 1 – Post-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  double_iui_1_post_wash_motility: { key: 'double_iui_1_post_wash_motility', label: 'Sample 1 – Post-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  double_iui_1_remarks: { key: 'double_iui_1_remarks', label: 'Sample 1 – Remarks', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  double_iui_2_volume: { key: 'double_iui_2_volume', label: 'Sample 2 – Volume', unit: 'ml', decimals: 1, defaultRange: {} },
  double_iui_2_pre_wash_sperm_count: { key: 'double_iui_2_pre_wash_sperm_count', label: 'Sample 2 – Pre-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  double_iui_2_pre_wash_motility: { key: 'double_iui_2_pre_wash_motility', label: 'Sample 2 – Pre-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  double_iui_2_post_wash_sperm_count: { key: 'double_iui_2_post_wash_sperm_count', label: 'Sample 2 – Post-wash Sperm Count', unit: 'million/ml', decimals: 0, defaultRange: {} },
  double_iui_2_post_wash_motility: { key: 'double_iui_2_post_wash_motility', label: 'Sample 2 – Post-wash Motility', unit: '%', decimals: 0, defaultRange: {} },
  double_iui_2_remarks: { key: 'double_iui_2_remarks', label: 'Sample 2 – Remarks', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  hb_electrophoresis: { key: 'hb_electrophoresis', label: 'Hb Electrophoresis', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  peripheral_smear: { key: 'peripheral_smear', label: 'Peripheral Smear', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  coombs_test: { key: 'coombs_test', label: 'Direct / Indirect Coombs Test', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  reticulocyte_count: { key: 'reticulocyte_count', label: 'Reticulocyte Count', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  widal: { key: 'widal', label: 'Widal', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  urine_culture: { key: 'urine_culture', label: 'Urine Culture & Sensitivity', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  blood_culture: { key: 'blood_culture', label: 'Blood Culture & Sensitivity', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  urine_pcr: { key: 'urine_pcr', label: 'Urine Protein/Creatinine Ratio (PCR)', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
  synovial_colour: { key: 'synovial_colour', label: 'Colour', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_clarity: { key: 'synovial_clarity', label: 'Clarity', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_viscosity: { key: 'synovial_viscosity', label: 'Viscosity', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_cell_count: { key: 'synovial_cell_count', label: 'Cell Count', unit: 'cells/cumm', decimals: 0, defaultRange: {} },
  synovial_crystals: { key: 'synovial_crystals', label: 'Crystals', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_gram_stain: { key: 'synovial_gram_stain', label: 'Gram Stain', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_afb_stain: { key: 'synovial_afb_stain', label: 'AFB Stain', unit: null, decimals: 0, kind: 'text', defaultRange: {} },
  synovial_protein: { key: 'synovial_protein', label: 'Protein', unit: 'g/dl', decimals: 2, defaultRange: {} },
  synovial_glucose: { key: 'synovial_glucose', label: 'Glucose', unit: 'mg/dl', decimals: 0, defaultRange: {} },
  synovial_ldh: { key: 'synovial_ldh', label: 'LDH', unit: 'U/L', decimals: 0, defaultRange: {} },
  synovial_ada: { key: 'synovial_ada', label: 'ADA', unit: 'U/L', decimals: 0, defaultRange: {} },
  synovial_culture: { key: 'synovial_culture', label: 'Synovial Fluid Culture & Sensitivity', unit: null, decimals: 0, kind: 'text', defaultValue: 'Result awaited', placeholder: 'Type the result when it comes back', defaultRange: {} },
} satisfies Record<string, ResultRowSpec>;

type LineKey = keyof typeof LINES;
const lines = (...keys: LineKey[]): ResultRowSpec[] => keys.map((key) => LINES[key]);

export const HAEM_TEMPLATE: ResultTemplate = {
  code: 'HAEM',
  title: 'HAEMATOLOGY',
  description: 'Complete Blood Count, ESR, blood group, Mantoux',
  sampleType: 'Blood',
  sumChecks: [{ keys: ['polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils'], total: 100, label: 'Differential count' }],
  members: [
    { testName: 'Haemoglobin', rows: lines('hb') },
    { testName: 'Total WBC Count (TC)', rows: lines('wbc') },
    { testName: 'Differential Count', rows: lines('polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils') },
    { testName: 'RBC Count', rows: lines('rbc') },
    { testName: 'Packed Cell Volume (PCV)', rows: lines('pcv') },
    { testName: 'MCV', rows: lines('mcv', 'mch', 'mchc', 'rdw_cv') },
    { testName: 'Platelet Count', rows: lines('platelets', 'mpv', 'pdw', 'pct') },
    { testName: 'ESR', rows: lines('esr_half_hour', 'esr_1_hour') },
    { testName: 'Blood Grouping & Rh Typing', rows: lines('blood_group', 'rh_typing') },
    { testName: 'Mantoux Test', rows: lines('mantoux_induration', 'mantoux_read_after', 'mantoux_result') },
  ],
};

export const SUGAR_TEMPLATE: ResultTemplate = {
  code: 'SUGAR',
  title: 'BLOOD SUGAR',
  description: 'Blood sugar, HbA1c, GCT, GTT',
  sampleType: 'Plasma',
  members: [
    { testName: 'Capillary Blood Glucose (CBG) - Strip test', rows: lines('cbg') },
    { testName: 'Random Blood Sugar (RBS)', rows: lines('rbs') },
    { testName: 'Fasting Blood Sugar (FBS)', rows: lines('fbs') },
    { testName: 'Post Prandial Blood Sugar (PPBS)', rows: lines('ppbs') },
    { testName: 'HbA1C', rows: lines('hba1c') },
    { testName: 'Glucose Challenge Test (GCT)', rows: lines('gct_glucose_given', 'gct_2_hour_blood_glucose', 'gct_2_hour_urine_glucose') },
    { testName: 'Glucose Tolerance Test (GTT)', rows: lines('gtt_glucose_given', 'gtt_fasting_blood_glucose', 'gtt_fasting_urine_glucose', 'gtt_1_hour_blood_glucose', 'gtt_1_hour_urine_glucose', 'gtt_2_hour_blood_glucose', 'gtt_2_hour_urine_glucose', 'gtt_3_hour_blood_glucose', 'gtt_3_hour_urine_glucose') },
  ],
};

export const RFT_TEMPLATE: ResultTemplate = {
  code: 'RFT',
  title: 'RENAL FUNCTION TEST',
  description: 'Urea, creatinine',
  sampleType: 'Serum',
  members: [
    { testName: 'Urea', rows: lines('urea') },
    { testName: 'Creatinine', rows: lines('creatinine') },
  ],
};

export const LFT_TEMPLATE: ResultTemplate = {
  code: 'LFT',
  title: 'LIVER FUNCTION TEST',
  description: 'Bilirubin, SGOT, SGPT, ALP, protein, albumin, globulin, A/G ratio',
  sampleType: 'Serum',
  members: [
    { testName: 'Bilirubin (Total+Direct)', rows: lines('tbil', 'dbil', 'ibil') },
    { testName: 'S G O T', rows: lines('sgot') },
    { testName: 'S G P T', rows: lines('sgpt') },
    { testName: 'Alk.Phosphatase', rows: lines('alp') },
    { testName: 'Protein', rows: lines('tp') },
    { testName: 'Albumin', rows: lines('alb') },
    { testName: 'A/G Ratio', rows: lines('glob', 'agr') },
  ],
};

export const LIPID_TEMPLATE: ResultTemplate = {
  code: 'LIPID',
  title: 'LIPID PROFILE',
  description: 'Cholesterol, triglycerides, HDL, LDL, VLDL',
  sampleType: 'Serum',
  members: [
    { testName: 'Total Cholesterol', rows: lines('tc') },
    { testName: 'Triglycerides', rows: lines('tg', 'vldl') },
    { testName: 'HDL', rows: lines('hdl', 'ldl', 'tc_hdl_ratio') },
  ],
};

export const ELEC_TEMPLATE: ResultTemplate = {
  code: 'ELEC',
  title: 'ELECTROLYTES',
  description: 'Sodium, potassium, chloride, bicarbonate',
  sampleType: 'Serum',
  members: [
    { testName: 'Sodium', rows: lines('sodium') },
    { testName: 'Potassium', rows: lines('potassium') },
    { testName: 'Chloride', rows: lines('chloride') },
    { testName: 'Bicarbonate', rows: lines('bicarbonate') },
  ],
};

export const COAG_TEMPLATE: ResultTemplate = {
  code: 'COAG',
  title: 'COAGULATION PROFILE',
  description: 'PT, INR, APTT, bleeding time, clotting time',
  sampleType: 'Plasma',
  members: [
    { testName: 'Prothrombin Time (PT)', rows: lines('pt_test', 'pt_control', 'isi') },
    { testName: 'INR', rows: lines('inr') },
    { testName: 'APTT', rows: lines('aptt_test', 'aptt_control') },
    { testName: 'Bleeding Time (BT)', rows: lines('bt') },
    { testName: 'Clotting Time (CT)', rows: lines('ct') },
  ],
};

export const IRON_TEMPLATE: ResultTemplate = {
  code: 'IRON',
  title: 'IRON PROFILE',
  description: 'Iron, TIBC, transferrin saturation, ferritin',
  sampleType: 'Serum',
  members: [
    { testName: 'Serum Iron', rows: lines('iron') },
    { testName: 'Total Iron Binding Capacity (TIBC)', rows: lines('tibc') },
    { testName: 'Transferrin Saturation', rows: lines('tsat') },
    { testName: 'Ferritin', rows: lines('ferritin') },
  ],
};

export const THYROID_TEMPLATE: ResultTemplate = {
  code: 'THYROID',
  title: 'THYROID PROFILE',
  description: 'T3, T4, TSH, FT3, FT4, Anti TPO',
  sampleType: 'Serum',
  members: [
    { testName: 'T3', rows: lines('t3') },
    { testName: 'T4', rows: lines('t4') },
    { testName: 'TSH', rows: lines('tsh') },
    { testName: 'FT3', rows: lines('free_t3') },
    { testName: 'FT4', rows: lines('free_t4') },
    { testName: 'Anti TPO', rows: lines('anti_tpo') },
  ],
};

export const BIO_TEMPLATE: ResultTemplate = {
  code: 'BIO',
  title: 'BIOCHEMISTRY',
  description: 'Uric acid, calcium, LDH, amylase, lipase, CRP, RA factor, ASO',
  sampleType: 'Serum',
  members: [
    { testName: 'Uric Acid (UA)', rows: lines('uric_acid') },
    { testName: 'Calcium', rows: lines('calcium') },
    { testName: 'Lactate Dehydrogenase (LDH)', rows: lines('ldh') },
    { testName: 'Serum Amylase', rows: lines('serum_amylase') },
    { testName: 'Serum Lipase', rows: lines('serum_lipase') },
    { testName: 'CRP', rows: lines('crp') },
    { testName: 'RA Factor (RF)', rows: lines('ra_factor') },
    { testName: 'ASO Titre', rows: lines('aso_titre') },
  ],
};

export const ENDO_TEMPLATE: ResultTemplate = {
  code: 'ENDO',
  title: 'ENDOCRINOLOGY',
  description: 'Hormones, vitamins, D-Dimer, Anti-CCP',
  sampleType: 'Serum',
  members: [
    { testName: 'Beta HCG', rows: lines('beta_hcg') },
    { testName: 'LH', rows: lines('lh') },
    { testName: 'FSH', rows: lines('fsh') },
    { testName: 'E2', rows: lines('e2') },
    { testName: 'FE3', rows: lines('fe3') },
    { testName: 'Progesterone', rows: lines('progesterone') },
    { testName: '17-OH-Progesterone', rows: lines('progesterone_17_oh') },
    { testName: 'Total Testosterone', rows: lines('total_testosterone') },
    { testName: 'DHEAS', rows: lines('dheas') },
    { testName: 'AMH', rows: lines('amh') },
    { testName: 'Prolactin', rows: lines('prolactin') },
    { testName: '25-OH-Vitamin D2', rows: lines('vitamin_d') },
    { testName: 'Vitamin B12', rows: lines('vitamin_b12') },
    { testName: 'D-Dimer', rows: lines('d_dimer') },
    { testName: 'Anti-CCP', rows: lines('anti_ccp') },
  ],
};

export const SERO_TEMPLATE: ResultTemplate = {
  code: 'SERO',
  title: 'SEROLOGY',
  description: 'HIV, HBsAg, HCV, VDRL, Dengue',
  sampleType: 'Serum',
  members: [
    { testName: 'HIV', rows: lines('hiv') },
    { testName: 'HBsAg', rows: lines('hbsag') },
    { testName: 'HCV', rows: lines('hcv') },
    { testName: 'VDRL', rows: lines('vdrl') },
    { testName: 'Dengue NS1 Ag + IgG-M Ab', rows: lines('dengue_ns1_antigen', 'dengue_igm_antibody', 'dengue_igg_antibody') },
  ],
};

export const URINE_TEMPLATE: ResultTemplate = {
  code: 'URINE',
  title: 'URINE EXAMINATION',
  description: 'Urine routine, urine analysis, pregnancy test',
  sampleType: 'Urine',
  members: [
    { testName: 'Urine Albumin', rows: lines('urine_albumin') },
    { testName: 'Urine Sugar', rows: lines('urine_sugar') },
    { testName: 'Urine Acetone', rows: lines('urine_acetone') },
    { testName: 'Urine Bile Salts-Bile Pigments (BS/BP)', rows: lines('bile_salt', 'bile_pigment') },
    { testName: 'Urobilinogen', rows: lines('urine_urobilinogen', 'urine_ph', 'urine_specific_gravity', 'urine_nitrite', 'urine_leucocyte_esterase') },
    { testName: 'Urine Deposits', rows: lines('urine_pus_cells', 'urine_epithelial_cells', 'urine_rbcs', 'urine_casts', 'urine_crystals', 'urine_bacteria', 'urine_others') },
    { testName: 'Urine Pregnancy Test (UPT)', rows: lines('upt') },
  ],
};

export const STOOL_TEMPLATE: ResultTemplate = {
  code: 'STOOL',
  title: 'STOOL EXAMINATION',
  description: 'Occult blood, ova / cyst',
  sampleType: 'Stool',
  members: [
    { testName: 'Stool for Occult Blood', rows: lines('stool_occult_blood') },
    { testName: 'Stool for Ova / Cyst', rows: lines('stool_ova', 'stool_cyst', 'stool_pus_cells', 'stool_rbc', 'stool_amoeba', 'stool_giardia') },
  ],
};

export const SEMEN_TEMPLATE: ResultTemplate = {
  code: 'SEMEN',
  title: 'SEMEN ANALYSIS',
  description: 'Semen analysis, IUI, double IUI',
  sampleType: 'Other',
  sumChecks: [{ keys: ['motile_active', 'motile_sluggish', 'motile_non'], total: 100, label: 'Motility' }],
  members: [
    { testName: 'Semen Analysis', rows: lines('semen_abstinence', 'semen_colour', 'semen_volume', 'semen_reaction', 'semen_viscosity', 'semen_liquefaction_time', 'motility_total', 'motile_active', 'motile_sluggish', 'motile_non', 'semen_total_sperm_count', 'semen_normal_forms_morphology', 'semen_others', 'semen_remarks') },
    { testName: 'Intra-Uterine Insemination (IUI)', rows: lines('iui_volume', 'iui_pre_wash_sperm_count', 'iui_pre_wash_motility', 'iui_post_wash_sperm_count', 'iui_post_wash_motility', 'iui_remarks') },
    { testName: 'Double IUI', rows: lines('double_iui_1_volume', 'double_iui_1_pre_wash_sperm_count', 'double_iui_1_pre_wash_motility', 'double_iui_1_post_wash_sperm_count', 'double_iui_1_post_wash_motility', 'double_iui_1_remarks', 'double_iui_2_volume', 'double_iui_2_pre_wash_sperm_count', 'double_iui_2_pre_wash_motility', 'double_iui_2_post_wash_sperm_count', 'double_iui_2_post_wash_motility', 'double_iui_2_remarks') },
  ],
};

export const TP3_TEMPLATE: ResultTemplate = {
  code: 'TP3',
  title: 'THYROID PROFILE 3',
  description: 'Billed as one test: T3, T4, TSH',
  sampleType: 'Serum',
  billedAsOneTest: true,
  members: [
    {
      testName: 'THYROID PROFILE 3',
      rows: lines(
        't3', 't4', 'tsh',
      ),
    },
  ],
};

export const ANEMIA1_TEMPLATE: ResultTemplate = {
  code: 'ANEMIA1',
  title: 'ANEMIA PROFILE 1',
  description: 'Billed as one test: iron profile, Hb electrophoresis and peripheral smear (sent out)',
  sampleType: 'Blood',
  billedAsOneTest: true,
  members: [
    {
      testName: 'ANEMIA PROFILE 1',
      rows: lines(
        'iron', 'tibc', 'tsat', 'ferritin', 'hb_electrophoresis', 'peripheral_smear',
      ),
    },
  ],
};

export const ANEMIA2_TEMPLATE: ResultTemplate = {
  code: 'ANEMIA2',
  title: 'ANEMIA PROFILE 2',
  description: 'Billed as one test: Anemia Profile 1, Coombs, reticulocyte count (sent out), stool routine',
  sampleType: 'Blood',
  billedAsOneTest: true,
  members: [
    {
      testName: 'ANEMIA PROFILE 2',
      rows: lines(
        'iron', 'tibc', 'tsat', 'ferritin', 'hb_electrophoresis', 'peripheral_smear', 'coombs_test', 'reticulocyte_count',
        'stool_occult_blood', 'stool_ova', 'stool_cyst', 'stool_pus_cells', 'stool_rbc', 'stool_amoeba', 'stool_giardia',
      ),
    },
  ],
};

export const FEVER_TEMPLATE: ResultTemplate = {
  code: 'FEVER',
  title: 'FEVER PROFILE',
  description: 'Billed as one test: CBC, ESR, CRP, RBS, RFT, LFT, Dengue, urine routine, Widal and cultures (sent out)',
  sampleType: 'Blood',
  billedAsOneTest: true,
  sumChecks: [{ keys: ['polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils'], total: 100, label: 'Differential count' }],
  members: [
    {
      testName: 'FEVER PROFILE',
      rows: lines(
        'hb', 'wbc', 'polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils', 'rbc',
        'pcv', 'mcv', 'mch', 'mchc', 'rdw_cv', 'platelets', 'mpv', 'pdw',
        'pct', 'esr_half_hour', 'esr_1_hour', 'crp', 'rbs', 'urea', 'creatinine', 'tbil',
        'dbil', 'ibil', 'sgot', 'sgpt', 'alp', 'tp', 'alb', 'glob',
        'agr', 'dengue_ns1_antigen', 'dengue_igm_antibody', 'dengue_igg_antibody', 'urine_albumin', 'urine_sugar', 'urine_pus_cells', 'urine_epithelial_cells',
        'urine_rbcs', 'urine_casts', 'urine_crystals', 'urine_bacteria', 'urine_others', 'widal', 'urine_culture', 'blood_culture',
      ),
    },
  ],
};

export const ANC_TEMPLATE: ResultTemplate = {
  code: 'ANC',
  title: 'ANC PROFILE',
  description: 'Billed as one test: CBC, RBS, HbA1c, RFT, LFT, LDH, uric acid, coagulation, serology, TSH, blood group, urine',
  sampleType: 'Blood',
  billedAsOneTest: true,
  sumChecks: [{ keys: ['polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils'], total: 100, label: 'Differential count' }],
  members: [
    {
      testName: 'ANC PROFILE',
      rows: lines(
        'hb', 'wbc', 'polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils', 'rbc',
        'pcv', 'mcv', 'mch', 'mchc', 'rdw_cv', 'platelets', 'mpv', 'pdw',
        'pct', 'rbs', 'hba1c', 'urea', 'creatinine', 'tbil', 'dbil', 'ibil',
        'sgot', 'sgpt', 'alp', 'tp', 'alb', 'glob', 'agr', 'ldh',
        'uric_acid', 'pt_test', 'pt_control', 'isi', 'inr', 'aptt_test', 'aptt_control', 'bt',
        'ct', 'hiv', 'hbsag', 'hcv', 'vdrl', 'tsh', 'blood_group', 'rh_typing',
        'urine_albumin', 'urine_sugar', 'urine_pus_cells', 'urine_epithelial_cells', 'urine_rbcs', 'urine_casts', 'urine_crystals', 'urine_bacteria',
        'urine_others', 'bile_salt', 'bile_pigment',
      ),
    },
  ],
};

export const LABOUR_TEMPLATE: ResultTemplate = {
  code: 'LABOUR',
  title: 'LABOUR PROFILE',
  description: 'Billed as one test: CBC, coagulation, RBS, RFT, LFT, uric acid, HIV, urine',
  sampleType: 'Blood',
  billedAsOneTest: true,
  sumChecks: [{ keys: ['polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils'], total: 100, label: 'Differential count' }],
  members: [
    {
      testName: 'LABOUR PROFILE',
      rows: lines(
        'hb', 'wbc', 'polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils', 'rbc',
        'pcv', 'mcv', 'mch', 'mchc', 'rdw_cv', 'platelets', 'mpv', 'pdw',
        'pct', 'pt_test', 'pt_control', 'isi', 'inr', 'aptt_test', 'aptt_control', 'bt',
        'ct', 'rbs', 'urea', 'creatinine', 'tbil', 'dbil', 'ibil', 'sgot',
        'sgpt', 'alp', 'tp', 'alb', 'glob', 'agr', 'uric_acid', 'hiv',
        'urine_albumin', 'urine_sugar', 'urine_pus_cells', 'urine_epithelial_cells', 'urine_rbcs', 'urine_casts', 'urine_crystals', 'urine_bacteria',
        'urine_others', 'bile_salt', 'bile_pigment',
      ),
    },
  ],
};

export const ECLAMPSIA_TEMPLATE: ResultTemplate = {
  code: 'ECLAMPSIA',
  title: 'ECLAMPSIA PROFILE',
  description: 'Billed as one test: CBC, coagulation, RBS, RFT, LFT, uric acid, LDH, urine, urine PCR (sent out)',
  sampleType: 'Blood',
  billedAsOneTest: true,
  sumChecks: [{ keys: ['polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils'], total: 100, label: 'Differential count' }],
  members: [
    {
      testName: 'ECLAMPSIA PROFILE',
      rows: lines(
        'hb', 'wbc', 'polymorphs', 'lymphocytes', 'eosinophils', 'monocytes', 'basophils', 'rbc',
        'pcv', 'mcv', 'mch', 'mchc', 'rdw_cv', 'platelets', 'mpv', 'pdw',
        'pct', 'pt_test', 'pt_control', 'isi', 'inr', 'aptt_test', 'aptt_control', 'bt',
        'ct', 'rbs', 'urea', 'creatinine', 'tbil', 'dbil', 'ibil', 'sgot',
        'sgpt', 'alp', 'tp', 'alb', 'glob', 'agr', 'uric_acid', 'ldh',
        'urine_albumin', 'urine_sugar', 'urine_pus_cells', 'urine_epithelial_cells', 'urine_rbcs', 'urine_casts', 'urine_crystals', 'urine_bacteria',
        'urine_others', 'bile_salt', 'bile_pigment', 'urine_pcr',
      ),
    },
  ],
};

export const SYNOVIAL_TEMPLATE: ResultTemplate = {
  code: 'SYNOVIAL',
  title: 'SYNOVIAL FLUID ANALYSIS',
  description: 'Billed as one test: fluid appearance, cells, stains, chemistry, culture (sent out)',
  sampleType: 'Other',
  billedAsOneTest: true,
  members: [
    {
      testName: 'SYNOVIAL FLUID ANALYSIS',
      rows: lines(
        'synovial_colour', 'synovial_clarity', 'synovial_viscosity', 'synovial_cell_count', 'synovial_crystals', 'synovial_gram_stain', 'synovial_afb_stain', 'synovial_protein',
        'synovial_glucose', 'synovial_ldh', 'synovial_ada', 'synovial_culture',
      ),
    },
  ],
};

/** In the order the order page shows their forms and the report prints their sections. */
export const LAB_TEMPLATES: ResultTemplate[] = [
  HAEM_TEMPLATE,
  SUGAR_TEMPLATE,
  RFT_TEMPLATE,
  LFT_TEMPLATE,
  LIPID_TEMPLATE,
  ELEC_TEMPLATE,
  COAG_TEMPLATE,
  IRON_TEMPLATE,
  THYROID_TEMPLATE,
  BIO_TEMPLATE,
  ENDO_TEMPLATE,
  SERO_TEMPLATE,
  URINE_TEMPLATE,
  STOOL_TEMPLATE,
  SEMEN_TEMPLATE,
  TP3_TEMPLATE,
  ANEMIA1_TEMPLATE,
  ANEMIA2_TEMPLATE,
  FEVER_TEMPLATE,
  ANC_TEMPLATE,
  LABOUR_TEMPLATE,
  ECLAMPSIA_TEMPLATE,
  SYNOVIAL_TEMPLATE,
];
