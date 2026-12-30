import type { ReactNode } from 'react';
import { LABEL_SIZE } from '../labelFormat';

/**
 * Makes one label the page's printout: a print target with the label's own page size and no
 * margins. Render it only while the label prints (useLabelPrint): two print targets on a page
 * print on top of each other. Put it after any other print target, so its page size wins.
 */
export function LabelPrint({ children }: { children: ReactNode }) {
  return (
    <div className="print-target hidden print:block">
      <style>{`@media print { @page { size: ${LABEL_SIZE.widthMm}mm ${LABEL_SIZE.heightMm}mm; margin: 0; } }`}</style>
      {children}
    </div>
  );
}

/**
 * The label itself, at its real size in millimetres: the same element is the on-screen preview and
 * the printout. Plain black Arial on white: a thermal label has no greys, and the app's theme
 * mustn't reach paper.
 */
export function LabelSheet({ children }: { children: ReactNode }) {
  return (
    <div
      className="box-border flex flex-col justify-center overflow-hidden bg-white text-left text-black"
      style={{
        width: `${LABEL_SIZE.widthMm}mm`,
        height: `${LABEL_SIZE.heightMm}mm`,
        padding: '3mm',
        fontFamily: 'Arial, Helvetica, sans-serif',
        fontSize: '10pt',
        lineHeight: 1.25,
      }}
    >
      {children}
    </div>
  );
}

/** "Name: value", the name in bold. A blank value still prints its name. */
export function LabelField({
  name,
  children,
  className,
}: {
  name: string;
  children?: ReactNode;
  className?: string;
}) {
  return (
    <span className={className}>
      <b>{name}:</b> {children}
    </span>
  );
}
