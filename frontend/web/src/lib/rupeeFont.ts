/**
 * The bundled font that draws only the ₹ sign (ADR-197) — declared in index.css with
 * `unicode-range: U+20B9`. A PC whose fonts have no ₹ (Windows 7 without Microsoft's rupee
 * update) showed every amount with an empty box in front. Each font list in the app names this
 * font after its own fonts and before the generic family, so a PC that has ₹ keeps drawing it
 * in its own font and only a PC without one falls back to this.
 */
export const RUPEE_FONT_FAMILY = "'HMS Rupee'";
