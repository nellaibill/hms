import type { DischargeSummaryFormValues, DischargeSummaryTemplate } from '@hms/shared';
import type { FieldPath } from 'react-hook-form';

// The ready-made wording of the hospital's Obstetrics and Gynaecology Word forms (ADR-284). It is
// offered on a button beside its box and never filled in by itself: it states findings and
// treatment, which only the doctor can say were so for this patient. What the forms leave open, and
// what was an example patient's own (ages, dates, sizes), is a ____ to fill in — printed as it is,
// it can still be written on by hand.

export type ObGynTemplate = Extract<DischargeSummaryTemplate, 'Obstetrics' | 'Gynaecology'>;

export function isObGynTemplate(template: DischargeSummaryTemplate): template is ObGynTemplate {
  return template === 'Obstetrics' || template === 'Gynaecology';
}

export interface TemplateText {
  /** What the button says. */
  label: string;
  text: string;
  /** Added below other text, it starts a paragraph of its own. */
  isParagraph?: boolean;
}

export type TemplateTexts = Partial<Record<FieldPath<DischargeSummaryFormValues>, TemplateText[]>>;

const STANDARD = 'Template text';

const lines = (...parts: string[]) => parts.join('\n');
const paragraphs = (...parts: string[]) => parts.join('\n\n');

const shared: TemplateTexts = {
  'obstetricsGynaecology.menstrualCycles': [{ label: STANDARD, text: 'Regular cycles, 5/28 days' }],
  'obstetricsGynaecology.maritalHistory': [{ label: STANDARD, text: 'Married for ____ years, non-consanguineous marriage' }],
  generalExamination: [{ label: STANDARD, text: lines('General condition fair', 'No pallor, No pedal edema') }],
};

const PREGNANCY = '{age} years old, G__ P__ L__ A__, at ____ weeks ____ days, with no co-morbidities, fetus with ____,';

const RMLE_NOTES =
  'RMLE given. A term live ____ baby of birth weight ____ kg was delivered as vertex at ____ on ____. Baby cried after delivery and was handed over to the paediatrician. Active management of 3rd stage of labour was done. Placenta and membranes delivered in toto. RMLE sutured in layers. Hemostasis ensured. Intra and post partum vitals stable.';

const lscsNotes = (sterilization: boolean) =>
  paragraphs(
    `LSCS${sterilization ? ' + sterilization' : ''} under SA on ____`,
    'Ind : ____',
    [
      'Pfannenstiel incision made, abdomen opened in layers. UV fold of peritoneum opened, bladder pushed down. Lower segment transverse incision made. Clear liquor drained. A term live ____ baby of ____ kg extracted as vertex/breech at ____ on ____. Baby cried after birth and was handed over to the paediatrician ____. Placenta and membranes delivered in toto. Uterine incision closed in single/two layers. Bilateral tubes and ovaries normal.',
      sterilization ? "Bilateral tubes sterilised by modified Pomeroy's technique." : '',
      'Hemostasis ensured. After verifying mop and instrument count abdomen closed in layers. CBD draining clear urine. Intra and post operative vitals stable.',
    ]
      .filter(Boolean)
      .join(' '),
  );

const obstetrics: TemplateTexts = {
  ...shared,
  historyOfPresentingIllness: [{ label: STANDARD, text: `${PREGNANCY} came with complaints of ____. Appreciating good fetal movements.` }],
  'obstetricsGynaecology.antenatalHistory': [
    {
      label: STANDARD,
      text: lines(
        'Spontaneous conception',
        'Regular ANC done thereafter.',
        'Folic acid was taken in 1st trimester.',
        'Iron and Calcium were taken regularly.',
        'Aneuploidy Screening – low risk.',
        '2 doses of Inj. TT taken',
        'All antenatal scans were normal.',
        'Normotensive and euglycemic',
        'Co-morbs - ____',
      ),
    },
  ],
  paFindings: [
    { label: STANDARD, text: lines('Uterus ~ term', 'Cephalic, fixed/mobile', 'FH+ and FM+', 'Relaxed/contractions') },
    { label: 'Previous CS', text: lines('Suprapubic transverse scar present', 'No scar tenderness') },
  ],
  'obstetricsGynaecology.investigations': [
    {
      label: STANDARD,
      text: 'CBC, ESR, RBS, Urea, Creatinine, Uric Acid, BS-BP, LDH, TSH, APTT, BT, CT, LFT, HIV, VDRL, HbsAg, Urine Routine, ECG. All reports enclosed.',
    },
  ],
  courseInHospital: [
    {
      label: 'FTND + RMLE',
      isParagraph: true,
      text: `${PREGNANCY} was admitted with complaints of ____ / Safe confinement. At admission CTG reactive. She was induced with foley's, followed by two doses of oral PGE1 50mcg, 6 hours apart. Augmentation of labor was done with ARM and Oxytocin acceleration. Labor epidural analgesia was given. She progressed well into labour. A term live ____ baby of birth weight ____ kg was delivered as vertex at ____ am/pm on ____. Intra and postpartum period uneventful.`,
    },
    {
      label: 'LSCS',
      isParagraph: true,
      text: `${PREGNANCY} was admitted with complaints of ____ / Safe confinement. After relevant pre op investigations & Anaesthesia clearance, patient underwent LSCS (+ sterilization) under SA on ____ in view of ____. A term/preterm live, ____ baby of birth weight ____ kg was extracted as vertex/breech at ____ am/pm on ____. Intra and post operative period uneventful.`,
    },
    {
      label: 'After delivery',
      isParagraph: true,
      text: lines(
        'Monitoring of BP, PR, Temp, SpO2, Hourly Urine output.',
        'Urinary Catheter removed after 24 hours postop.',
        'Patient voided spontaneously 2 hours later.',
        'Resumed oral fluids 24 hours after surgery and on normal diet.',
        'Ambulated',
        'Wound care and Perineal care given daily',
        'Baby consulted by paediatrician and is fit for discharge.',
      ),
    },
  ],
  'obstetricsGynaecology.treatmentGiven': [
    {
      label: STANDARD,
      text: lines(
        '1. Inj. Cefoperazone Sulbactum 1g IV 1-0-1 x 5 days',
        '2. Inj. Metronidazole 500mg IV 1-1-1 x 2 days',
        '3. Inj. Paracetamol 1g IV 1-1-1',
        '4. Inj. Ranitidine 50mg IV 1-0-1 x 2 days',
        '5. IV Fluids',
      ),
    },
  ],
  operativeNotes: [
    { label: 'FTND + RMLE', isParagraph: true, text: paragraphs('FTND + RMLE on ____', RMLE_NOTES) },
    { label: 'LSCS', isParagraph: true, text: lscsNotes(false) },
    { label: 'LSCS + sterilization', isParagraph: true, text: lscsNotes(true) },
    {
      label: 'Postpartum sterilization',
      isParagraph: true,
      text: paragraphs(
        'Postpartum sterilization under SA on ____',
        "Patient positioned. Parts painted and draped under aseptic precautions. Fundus of the uterus palpated and a small linear incision of 2-3 cm was made 3 finger breadths below the fundus. Abdomen opened in layers. Bilateral tubes and ovaries identified and were normal. Bilateral fallopian tubes were sterilized by modified Pomeroy's technique. Hemostasis ensured. After verifying mop and instrument count abdomen closed in layers. Intra and post operative vitals stable.",
      ),
    },
  ],
  conditionAtDischarge: [
    {
      label: STANDARD,
      text: lines('Patient comfortable', 'Afebrile, Vitals stable', 'Wound healing and healthy', 'Baby mother side, Feeding well and Active'),
    },
  ],
  'obstetricsGynaecology.dischargeAdvice': [
    {
      label: STANDARD,
      text: lines(
        'Avoid exertion, Physical activity as tolerated',
        'Drink 5 litres of water per day',
        'Diet – ____',
        'Ambulate well',
        'Avoid native medicines',
        'Perineal Hygiene/Wound care',
        'HPV vaccine after 45 days',
        'Temporary contraception (Copper T insertion) after 45 days / Sterilisation counselling given',
        'Exclusive breast feeding for 6 months',
      ),
    },
    // The form lists these for the patients they apply to.
    { label: 'Hypertensive', text: 'Recheck BP after 2 weeks' },
    { label: 'GDM', text: 'FBS/PPBS after 6 weeks' },
    { label: 'Thyroid', text: 'TFT after 6 weeks' },
  ],
  reviewInstructions: [{ label: STANDARD, text: '15 days from date of discharge' }],
  emergencyInstructions: [
    { label: STANDARD, text: lines('Severe Bleeding PV', 'Excessive abdominal pain', 'Fever with chills and rigors', 'Foul Smelling Lochia') },
    { label: 'Hypertensive', text: 'Headache, Nausea, Vomiting, Epigastric pain, Blurring of vision' },
  ],
};

const gynaecology: TemplateTexts = {
  ...shared,
  historyOfPresentingIllness: [
    {
      label: STANDARD,
      text: '{age} years, P__ L__, previous ____ LSCS, LCB: ____ years, came with the complaints of heavy and prolonged menstrual bleeding for the past ____ months, associated with passage of clots and dysmenorrhoea. She was on hormones (____) for the last ____ cycles. However no relief of symptoms. No h/o abnormal white discharge per vaginum. No bowel/bladder complaints. No h/o LOA/LOW. Scan done showed ____. Tumor markers ____.',
    },
  ],
  'obstetricsGynaecology.obstetricHistory': [{ label: STANDARD, text: 'P__ L__, ____ FTND/LSCS, LCB: ____ years, Sterilised.' }],
  familyHistory: [{ label: STANDARD, text: 'No h/o gynaecological/colon/breast malignancies in family members.' }],
  'obstetricsGynaecology.investigations': [
    {
      label: STANDARD,
      text: 'CBC, ESR, RBS, Urea, Creatinine, Uric Acid, BS-BP, LDH, TSH, APTT, PT, BT, CT, LFT, HIV, VDRL, HbsAg, HCV, Urine Routine, USG abdomen, PAP smear, ECG, ECHO, CXR. All reports enclosed.',
    },
  ],
  courseInHospital: [
    {
      label: 'Surgery',
      isParagraph: true,
      text: '{age} years, P__ L__, previous ____ LSCS, LCB: ____ years, not sterilized was admitted for the surgical management of ____. After relevant preop investigations and Anaesthesia clearance, she underwent ____ under GA on ____. Thromboprophylaxis was given for ____ days. GRBS monitoring was done and ____. Intraop and postop periods were uneventful.',
    },
    {
      label: 'After surgery',
      isParagraph: true,
      text: lines(
        'Monitoring of BP, PR, Temp, SpO2, Hourly Urine output.',
        'CBD retained for 24 hours.',
        'Patient voided spontaneously 2 hours later.',
        'Resumed oral fluids 24 hours after surgery and on normal diet.',
        'Ambulated well.',
        'Wound care given daily.',
      ),
    },
  ],
  'obstetricsGynaecology.treatmentGiven': [
    {
      label: STANDARD,
      text: lines(
        '1. Inj. Cefoperazone Sulbactum 1g IV 1-0-1 x 5 days',
        '2. Inj. Metronidazole 500mg IV 1-1-1 x 2 days',
        '3. Inj. Paracetamol 1g IV 1-1-1',
        '4. Inj. Ranitidine 50mg IV 1-0-1 x 2 days',
        '5. Inj. Enoxaparin 0.4ml SC x 3 days',
        '6. IV Fluids',
      ),
    },
  ],
  procedureName: [{ label: STANDARD, text: 'Total Abdominal Hysterectomy + Bilateral salpingectomy under General Anaesthesia on ____' }],
  operativeNotes: [
    {
      label: STANDARD,
      text: paragraphs(
        'Indication: ____',
        'Patient positioned. Parts painted and draped. Under aseptic precautions, Pfannenstiel incision made over the abdomen. Abdomen opened in layers.',
        lines('Findings:', '1) Uterus ____', '2) Bilateral fallopian tubes normal', '3) Bilateral ovaries normal and retained.'),
        "Bilateral round ligament and fallopian tube clamped cut and ligated. Bilateral ovarian ligament clamped, cut and ligated. UV fold of peritoneum opened; bladder pushed down. Bilateral uterine vessels clamped, cut and ligated. Bilateral Mackenrodt's and uterosacrals clamped, cut and ligated. Vault opened circumferentially at the level of uterosacrals, Specimen removed and sent for HPE. Vault angles secured and vault closed with vicryl 1-0 sutures. Haemostasis ensured. After verifying mop and instrument count abdomen closed in layers. CBD draining clear urine. Intra operative vitals stable.",
      ),
    },
  ],
  conditionAtDischarge: [
    { label: STANDARD, text: lines('Patient comfortable', 'Afebrile, Vitals stable', 'Wound healing and healthy', 'Ambulating well') },
  ],
  'obstetricsGynaecology.dischargeAdvice': [
    {
      label: STANDARD,
      text: lines(
        'Avoid lifting heavy weights, straining for stools for 3 months',
        'Drink 5 litres of water per day',
        'Diet – ____',
        'Ambulate well',
      ),
    },
  ],
  reviewInstructions: [{ label: STANDARD, text: '10 days from date of discharge' }],
  emergencyInstructions: [{ label: STANDARD, text: lines('Severe Bleeding PV', 'Excessive abdominal pain', 'Fever with chills and rigors') }],
};

export const TEMPLATE_TEXTS: Record<ObGynTemplate, TemplateTexts> = { Obstetrics: obstetrics, Gynaecology: gynaecology };

/** The box's text with the ready-made wording added below what is already there, the patient's age
 * filled in. Adding the same wording twice changes nothing. */
export function withTemplateText(current: string, { text, isParagraph }: TemplateText, age: string): string {
  const wording = text.replace('{age}', /\d+/.exec(age)?.[0] ?? '____');
  if (!current.trim()) return wording;
  return current.includes(wording) ? current : `${current.trimEnd()}${isParagraph ? '\n\n' : '\n'}${wording}`;
}

export const EMERGENCY_REVIEW_PROMPT = 'Report to hospital immediately in case of:';
