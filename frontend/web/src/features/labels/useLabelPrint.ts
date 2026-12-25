import { useEffect, useState } from 'react';

/**
 * Prints one label at a time. `printLabel(fields)` hands the fields back as `label`, for the page
 * to render inside a LabelPrint, then opens the browser's print dialog; once that closes, `label`
 * is null again and the page's own print (Print, Ctrl+P) is what it was.
 */
export function useLabelPrint<T>() {
  const [label, setLabel] = useState<T | null>(null);

  useEffect(() => {
    if (label === null) return;
    const finish = () => setLabel(null);
    window.addEventListener('afterprint', finish);
    // Let the label render into the print target before the print dialog reads the page.
    const timer = setTimeout(() => window.print(), 100);
    return () => {
      clearTimeout(timer);
      window.removeEventListener('afterprint', finish);
    };
  }, [label]);

  return { label, printLabel: (fields: T) => setLabel(fields) };
}
