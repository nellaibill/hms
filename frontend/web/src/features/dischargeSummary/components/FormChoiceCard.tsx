import type { DischargeSummaryTemplate } from '@hms/shared';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';

interface FormChoiceCardProps {
  choices: DischargeSummaryTemplate[];
  /** null until one is chosen. */
  value: DischargeSummaryTemplate | null;
  onChange: (template: DischargeSummaryTemplate) => void;
}

/** For a department that covers both Obstetrics and Gynaecology (ADR-284): which of the two forms
 * this summary is filled in and printed on. */
export function FormChoiceCard({ choices, value, onChange }: FormChoiceCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-base">Discharge Summary Form</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-wrap items-center gap-3">
        <div role="group" aria-label="Discharge summary form" className="flex flex-wrap gap-2">
          {choices.map((choice) => (
            <Button
              key={choice}
              type="button"
              variant={choice === value ? 'default' : 'outline'}
              aria-pressed={choice === value}
              onClick={() => onChange(choice)}
            >
              {choice}
            </Button>
          ))}
        </div>
        <p className="text-sm text-muted-foreground">
          {value ? 'You can switch until the summary is finalized. What is already typed is kept.' : 'Choose the form for this patient to continue.'}
        </p>
      </CardContent>
    </Card>
  );
}
