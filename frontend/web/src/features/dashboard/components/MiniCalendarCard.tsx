import { CalendarDays } from 'lucide-react';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { hospitalDateParts, serverNow } from '@/lib/hospitalTime';
import { cn } from '@/lib/utils';
import { useAuth } from '@/features/auth/AuthContext';
import { isoDateRangesOverlap, parseIsoDate, useCalendarEventsQuery } from '@/features/calendarEvents';

const WEEKDAYS = ['S', 'M', 'T', 'W', 'T', 'F', 'S'];

function toIsoDate(year: number, month: number, day: number): string {
  return `${year}-${String(month + 1).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
}

export function MiniCalendarCard() {
  // Today in India by the server's clock (ADR-147); the month grid is plain calendar arithmetic.
  const today = hospitalDateParts();
  const year = today.year;
  const month = today.month - 1;
  const monthLabel = serverNow().toLocaleDateString('en-IN', { month: 'long', year: 'numeric' });

  const firstWeekday = new Date(Date.UTC(year, month, 1)).getUTCDay();
  const daysInMonth = new Date(Date.UTC(year, month + 1, 0)).getUTCDate();

  // ADR-235: events need the Calendar feature and engagement.view; without them the card keeps
  // its month grid and says "No events this month." instead of asking and being refused.
  const { hasFeature, hasPermission } = useAuth();
  const eventsQuery = useCalendarEventsQuery(hasFeature('calendar') && hasPermission('engagement.view'));
  const allEvents = eventsQuery.data ?? [];

  const monthStartIso = toIsoDate(year, month, 1);
  const monthEndIso = toIsoDate(year, month, daysInMonth);
  const monthEvents = allEvents.filter((event) => isoDateRangesOverlap(event.startDate, event.endDate, monthStartIso, monthEndIso));

  const eventDates = new Set<number>();
  for (let day = 1; day <= daysInMonth; day++) {
    const dayIso = toIsoDate(year, month, day);
    if (monthEvents.some((event) => isoDateRangesOverlap(event.startDate, event.endDate, dayIso, dayIso))) {
      eventDates.add(day);
    }
  }

  const upcomingEvents = [...monthEvents]
    .sort((a, b) => a.startDate.localeCompare(b.startDate))
    .slice(0, 4)
    .map((event) => ({ date: parseIsoDate(event.startDate).getUTCDate(), label: event.title }));

  const cells: (number | null)[] = [...Array(firstWeekday).fill(null), ...Array.from({ length: daysInMonth }, (_, i) => i + 1)];

  return (
    <Card className="flex h-full flex-col transition-shadow hover:shadow-soft-lg">
      <CardHeader className="flex-row items-center gap-2.5 space-y-0 pb-3">
        <span className="flex h-8 w-8 items-center justify-center rounded-md bg-info/10 text-info">
          <CalendarDays className="h-4 w-4" />
        </span>
        <div>
          <CardTitle className="text-base">Calendar</CardTitle>
          <CardDescription className="mt-0.5">{monthLabel}</CardDescription>
        </div>
      </CardHeader>
      <CardContent className="flex flex-1 flex-col gap-4 pt-0">
        <div>
          <div className="grid grid-cols-7 gap-1 text-center text-[11px] font-medium text-muted-foreground">
            {WEEKDAYS.map((day, i) => (
              <span key={`${day}-${i}`}>{day}</span>
            ))}
          </div>
          <div className="mt-1 grid grid-cols-7 gap-1">
            {cells.map((day, i) => {
              const isToday = day === today.day;
              const hasEvent = day !== null && eventDates.has(day);
              return (
                <div
                  key={i}
                  className={cn(
                    'relative flex h-7 items-center justify-center rounded-md text-xs',
                    day === null && 'invisible',
                    isToday ? 'bg-primary font-semibold text-primary-foreground' : 'text-foreground hover:bg-accent',
                  )}
                >
                  {day}
                  {hasEvent && !isToday && <span className="absolute bottom-0.5 h-1 w-1 rounded-full bg-primary" />}
                </div>
              );
            })}
          </div>
        </div>

        <div className="mt-auto flex flex-col gap-2 border-t border-border pt-3">
          {eventsQuery.isPending ? (
            <p className="text-xs text-muted-foreground">Loading events…</p>
          ) : upcomingEvents.length === 0 ? (
            <p className="text-xs text-muted-foreground">No events this month.</p>
          ) : (
            upcomingEvents.map((event, index) => (
              <div key={`${event.date}-${index}`} className="flex items-center gap-2 text-xs">
                <span className="flex h-5 w-8 shrink-0 items-center justify-center rounded bg-accent font-medium tabular-nums text-accent-foreground">
                  {event.date}
                </span>
                <span className="truncate text-muted-foreground">{event.label}</span>
              </div>
            ))
          )}
        </div>
      </CardContent>
    </Card>
  );
}
