import type { UseFormRegisterReturn } from 'react-hook-form';

/** A new word starts after any character that isn't a letter or a digit: a space, a dot (initials
 * like "S.Karthikeyan"), a hyphen, an apostrophe, a slash ("B/O"). The same rule as the server's
 * NameCase and PostgreSQL's initcap (ADR-182), so a name reads the same however it was saved. */
const WORD_BREAK = /[^\p{L}\p{Nd}]/u;

/**
 * A patient's first/last name as Registration and Edit Patient keep it: every word starts with a
 * capital letter and the rest of it is small, however it was typed —
 * "kalaiselvi" / "KALAISELVI" → "Kalaiselvi", "s.KARTHIKEYAN" → "S.Karthikeyan", "b/o mariammal" →
 * "B/O Mariammal".
 * Never changes the length (a character whose other case is longer is left alone), so the caret
 * can stay where it was while typing. Tamil script has no case and passes through unchanged.
 */
export function toNameCase(value: string): string {
  let startOfWord = true;
  let result = '';
  for (const ch of value) {
    const cased = startOfWord ? ch.toUpperCase() : ch.toLowerCase();
    result += cased.length === ch.length ? cased : ch;
    startOfWord = WORD_BREAK.test(ch);
  }
  return result;
}

function applyNameCase(target: unknown) {
  if (!(target instanceof HTMLInputElement)) return;
  const formatted = toNameCase(target.value);
  if (formatted === target.value) return;
  const { selectionStart, selectionEnd } = target;
  target.value = formatted;
  if (selectionStart !== null && selectionEnd !== null) target.setSelectionRange(selectionStart, selectionEnd);
}

/**
 * `register('firstName')` for a name input that reformats with toNameCase as it's typed or pasted.
 * Skipped mid-composition (an IME, or an Android keyboard still composing the word) so the
 * keyboard isn't fought; leaving the field catches whatever that skipped.
 */
export function withNameCase<TName extends string>(registration: UseFormRegisterReturn<TName>): UseFormRegisterReturn<TName> {
  return {
    ...registration,
    onChange: (event) => {
      const composing = (event as { nativeEvent?: { isComposing?: boolean } }).nativeEvent?.isComposing === true;
      if (!composing) applyNameCase(event.target);
      return registration.onChange(event);
    },
    onBlur: (event) => {
      applyNameCase(event.target);
      return registration.onBlur(event);
    },
  };
}
