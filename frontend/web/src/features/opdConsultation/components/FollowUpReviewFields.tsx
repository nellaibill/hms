import type { OpdConsultationFormValues } from '@hms/shared';
import { useState } from 'react';
import { useWatch, type Control, type UseFormRegister, type UseFormSetValue } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { hospitalToday } from '@/lib/hospitalTime';
import { REVIEW_SPANS, rawReviewDate, reviewDateFor, skipSunday, weekdayName, type ReviewSpan } from '../reviewDate';
import { textareaClassName } from './textareaClassName';

/**
 * Follow-up / Review: quick buttons (1 Week … 6 Months) fill the Review Date from the hospital's
 * today, so the doctor needn't page through the calendar. The OPD doesn't see patients on Sunday:
 * a date that falls on one, from a button or picked by hand, moves to the Monday after, and the
 * note under the date says so.
 */
export function FollowUpReviewFields({
  control,
  register,
  setValue,
}: {
  control: Control<OpdConsultationFormValues>;
  register: UseFormRegister<OpdConsultationFormValues>;
  setValue: UseFormSetValue<OpdConsultationFormValues>;
}) {
  const reviewDate = useWatch({ control, name: 'reviewDate' }) ?? '';
  // Set when the date shown was moved off a Sunday, so the note can say so; cleared by any
  // other change.
  const [movedOffSunday, setMovedOffSunday] = useState(false);
  const today = hospitalToday();

  const pickSpan = (span: ReviewSpan) => {
    const asked = rawReviewDate(span, hospitalToday());
    const date = skipSunday(asked);
    setValue('reviewDate', date, { shouldDirty: true, shouldValidate: true });
    setMovedOffSunday(date !== asked);
  };

  const reviewDateField = register('reviewDate', {
    onChange: () => setMovedOffSunday(false),
    // On leaving the box, not on each change: typing a year fires a change per digit, and moving
    // a half-typed date would fight the doctor's typing.
    onBlur: (event: React.FocusEvent<HTMLInputElement>) => {
      const picked = event.target.value;
      const date = skipSunday(picked);
      if (date !== picked) {
        setValue('reviewDate', date, { shouldDirty: true, shouldValidate: true });
        setMovedOffSunday(true);
      }
    },
  });

  const weekday = weekdayName(reviewDate);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-1.5">
        <span id="reviewAfterLabel" className="text-sm font-medium leading-none">
          Review after
        </span>
        <div role="group" aria-labelledby="reviewAfterLabel" className="flex flex-wrap gap-2">
          {REVIEW_SPANS.map((span) => {
            const selected = reviewDate !== '' && reviewDate === reviewDateFor(span, today);
            return (
              <Button
                key={span.key}
                type="button"
                size="sm"
                variant={selected ? 'default' : 'outline'}
                aria-pressed={selected}
                onClick={() => pickSpan(span)}
              >
                {span.label}
              </Button>
            );
          })}
        </div>
      </div>
      <div className="flex flex-wrap gap-4">
        <div className="flex flex-1 flex-col gap-1.5" style={{ minWidth: 160 }}>
          <Label htmlFor="reviewDate">Review Date</Label>
          <Input id="reviewDate" type="date" aria-describedby="reviewDateDay" {...reviewDateField} />
          <p id="reviewDateDay" className="min-h-4 text-xs text-muted-foreground">
            {weekday && (movedOffSunday ? `${weekday} (moved from Sunday)` : weekday)}
          </p>
        </div>
        <div className="flex flex-[2] flex-col gap-1.5" style={{ minWidth: 240 }}>
          <Label htmlFor="followUpInstructions">Follow-up Instructions</Label>
          <textarea id="followUpInstructions" rows={2} className={textareaClassName} {...register('followUpInstructions')} />
        </div>
      </div>
    </div>
  );
}
