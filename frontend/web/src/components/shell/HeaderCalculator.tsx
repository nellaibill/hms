import { useEffect, useState } from 'react';
import { Calculator as CalculatorIcon } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { cn } from '@/lib/utils';
import { DropdownMenu, DropdownMenuContent, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { HeaderIconLabel } from '@/components/shell/HeaderIconLabel';

type Operator = '+' | '-' | '×' | '÷';

function compute(a: number, b: number, operator: Operator): number {
  switch (operator) {
    case '+':
      return a + b;
    case '-':
      return a - b;
    case '×':
      return a * b;
    case '÷':
      return b === 0 ? NaN : a / b;
  }
}

/** Drops binary rounding noise, so 100 × 7% reads 7 rather than 7.000000000000001. */
function tidy(value: number): number {
  return Number(value.toPrecision(15));
}

const KEYS: Array<{ label: string; span?: number }> = [
  { label: '7' }, { label: '8' }, { label: '9' }, { label: '÷' },
  { label: '4' }, { label: '5' }, { label: '6' }, { label: '×' },
  { label: '1' }, { label: '2' }, { label: '3' }, { label: '-' },
  { label: '0', span: 2 }, { label: '.' }, { label: '+' },
];

/** A small self-contained calculator (+ - × ÷ %) — no backend, just local arithmetic state. */
function Calculator() {
  const [display, setDisplay] = useState('0');
  const [stored, setStored] = useState<number | null>(null);
  const [pendingOp, setPendingOp] = useState<Operator | null>(null);
  const [awaitingOperand, setAwaitingOperand] = useState(false);
  // The second number was just turned into a percentage: it counts as entered, but can't be typed onto.
  const [percentApplied, setPercentApplied] = useState(false);

  function clear() {
    setDisplay('0');
    setStored(null);
    setPendingOp(null);
    setAwaitingOperand(false);
    setPercentApplied(false);
  }

  function inputDigit(digit: string) {
    if (awaitingOperand || percentApplied) {
      setDisplay(digit === '.' ? '0.' : digit);
      setAwaitingOperand(false);
      setPercentApplied(false);
      return;
    }
    if (digit === '.' && display.includes('.')) return;
    setDisplay(display === '0' && digit !== '.' ? digit : display + digit);
  }

  function applyOperator(operator: Operator) {
    const value = Number.parseFloat(display);
    if (stored !== null && pendingOp && !awaitingOperand) {
      const result = compute(stored, value, pendingOp);
      setDisplay(String(percentApplied ? tidy(result) : result));
      setStored(percentApplied ? tidy(result) : result);
    } else {
      setStored(value);
    }
    setPendingOp(operator);
    setAwaitingOperand(true);
    setPercentApplied(false);
  }

  // As on a phone or Windows calculator: after + or - it is that percentage of the first number
  // (200 + 10% = 220), otherwise the number over 100 (200 × 10% = 20, and 50% alone is 0.5).
  function percent() {
    const value = Number.parseFloat(display);
    if (stored === null || !pendingOp) {
      setDisplay(String(tidy(value / 100)));
      setAwaitingOperand(true);
      return;
    }
    if (awaitingOperand) return; // no second number typed yet
    const ofFirstNumber = pendingOp === '+' || pendingOp === '-';
    setDisplay(String(tidy(ofFirstNumber ? (stored * value) / 100 : value / 100)));
    setPercentApplied(true);
  }

  function equals() {
    if (stored === null || !pendingOp) return;
    const value = Number.parseFloat(display);
    const result = compute(stored, value, pendingOp);
    setDisplay(String(percentApplied ? tidy(result) : result));
    setStored(null);
    setPendingOp(null);
    setAwaitingOperand(true);
    setPercentApplied(false);
  }

  function backspace() {
    if (awaitingOperand || percentApplied) return;
    setDisplay(display.length > 1 ? display.slice(0, -1) : '0');
  }

  function handleKey(label: string) {
    if (label === '+' || label === '-' || label === '×' || label === '÷') {
      applyOperator(label);
    } else {
      inputDigit(label);
    }
  }

  // While the calculator is open, the keyboard types into it: digits, the decimal point, + - * / %,
  // Enter or = for the result, Backspace to delete a digit, and Delete or C to clear. Listening on
  // the window means it works wherever focus sits inside the open menu, e.g. on a key just clicked.
  // Re-attached on every render so the listener always sees the current display state.
  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.ctrlKey || event.metaKey || event.altKey) return;
      const key = event.key;
      if (/^[0-9]$/.test(key) || key === '.') inputDigit(key);
      else if (key === '+' || key === '-') applyOperator(key);
      else if (key === '*' || key === 'x' || key === 'X') applyOperator('×');
      else if (key === '/') applyOperator('÷');
      else if (key === '%') percent();
      else if (key === 'Enter' || key === '=') equals();
      else if (key === 'Backspace') backspace();
      else if (key === 'Delete' || key === 'c' || key === 'C') clear();
      else return;
      // Stops Enter from also clicking whichever calculator key has focus, and '/' from opening
      // the browser's quick find.
      event.preventDefault();
    }
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  });

  return (
    <div className="w-[31.5rem] max-w-[calc(100vw-2rem)] p-2">
      <div className="mb-4 rounded-md bg-muted px-5 py-4 text-right text-4xl font-mono tabular-nums text-foreground">{display}</div>
      <div className="grid grid-cols-4 gap-2">
        {KEYS.map((key) => (
          <Button
            key={key.label}
            type="button"
            variant="outline"
            className={cn('h-[4.5rem] text-[1.6875rem]', key.span === 2 && 'col-span-2')}
            onClick={() => handleKey(key.label)}
          >
            {key.label}
          </Button>
        ))}
        <Button type="button" variant="secondary" className="h-[4.5rem] text-[1.6875rem]" onClick={clear}>
          C
        </Button>
        <Button type="button" variant="outline" className="h-[4.5rem] text-[1.6875rem]" onClick={percent}>
          %
        </Button>
        <Button type="button" variant="default" className="col-span-2 h-[4.5rem] text-[1.6875rem]" onClick={equals}>
          =
        </Button>
      </div>
    </div>
  );
}

/** Labeled "Tools" in the top bar (matches the app's updated header design) — still just the
 * calculator popover underneath for now; the label is generic in case more tools join it later. */
export function HeaderCalculator() {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="icon" className="h-auto w-auto px-2.5 py-1" aria-label="Tools">
          <HeaderIconLabel icon={CalculatorIcon} label="Tools" showChevron />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" onCloseAutoFocus={(event) => event.preventDefault()}>
        <Calculator />
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
