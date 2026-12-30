import { Switch } from '@/components/ui/switch';
import { HR_CARD_GROUPS, hrCardMenuKey } from '@/features/hr/hrHubCards';

interface HrCardsListProps {
  hiddenMenus: readonly string[];
  onChange: (keys: readonly string[], shown: boolean) => void;
  readOnly?: boolean;
}

/**
 * ADR-241: the HR hub's cards this role sees, kept among its hidden menus. Each group's switch
 * turns all its cards on or off; each card has its own switch too. A card also needs the HR
 * feature and Workforce and Administration View.
 */
export function HrCardsList({ hiddenMenus, onChange, readOnly }: HrCardsListProps) {
  const hidden = new Set(hiddenMenus);
  return (
    <div className="grid gap-x-8 gap-y-5 lg:grid-cols-2">
      {HR_CARD_GROUPS.map((group) => {
        const keys = group.cards.map((card) => hrCardMenuKey(card.key));
        const anyOn = keys.some((key) => !hidden.has(key));
        return (
          <section key={group.title} className="flex flex-col">
            <div className="flex items-center justify-between gap-3 border-b border-border pb-2">
              <h3 className="text-sm font-semibold text-foreground">{group.title}</h3>
              <Switch checked={anyOn} onCheckedChange={(value) => onChange(keys, value)} disabled={readOnly} aria-label={`Show all of ${group.title}`} />
            </div>
            {group.cards.map((card) => {
              const key = hrCardMenuKey(card.key);
              return (
                <div key={card.key} className="flex items-center justify-between gap-3 border-b border-border py-2 pl-4">
                  <p className="text-sm text-foreground">{card.label}</p>
                  <Switch checked={!hidden.has(key)} onCheckedChange={(value) => onChange([key], value)} disabled={readOnly} aria-label={`Show ${card.label}`} />
                </div>
              );
            })}
          </section>
        );
      })}
    </div>
  );
}
