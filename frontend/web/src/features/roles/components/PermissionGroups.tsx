import { Switch } from '@/components/ui/switch';
import { cn } from '@/lib/utils';
import type { ModuleRow, PermissionGroup, PermissionSwitch, ScopeSwitch } from '../permissionCatalog';
import { PERMISSION_ACTIONS, PERMISSION_ACTION_LABELS } from '../types';

interface GroupProps {
  granted: ReadonlySet<string>;
  onToggle: (key: string, on: boolean) => void;
  onSetKeys: (on: readonly string[], off: readonly string[]) => void;
  readOnly?: boolean;
}

/** One group of a Roles page section (ADR-234): switches, Off/Today/Any day choices, or module rows. */
export function PermissionGroupView({ group, ...props }: GroupProps & { group: PermissionGroup }) {
  const missing = group.kind !== 'modules' && group.requires && !props.granted.has(group.requires.key) ? group.requires : undefined;

  return (
    <section className="flex flex-col gap-2">
      <div>
        <h3 className="text-sm font-semibold text-foreground">{group.title}</h3>
        {group.description && <p className="text-xs text-muted-foreground">{group.description}</p>}
        {missing && <p className="mt-1 text-xs font-medium text-amber-700">Needs "{missing.label}" under Bills — without it these have no effect.</p>}
      </div>
      <div className={cn(missing && 'opacity-60')}>
        {group.kind === 'switches' && <SwitchGrid switches={group.switches} {...props} />}
        {group.kind === 'scopes' && (
          <div className="grid gap-x-8 xl:grid-cols-2">
            {group.scopes.map((scope) => (
              <ScopeRow key={scope.label} scope={scope} {...props} />
            ))}
          </div>
        )}
        {group.kind === 'modules' && <ModuleTable rows={group.rows} {...props} />}
      </div>
    </section>
  );
}

function SwitchGrid({ switches, granted, onToggle, readOnly }: GroupProps & { switches: readonly PermissionSwitch[] }) {
  return (
    <div className="grid gap-x-8 sm:grid-cols-2 2xl:grid-cols-3">
      {switches.map((item) => (
        <div key={item.key} className="flex items-start justify-between gap-3 border-b border-border py-2.5">
          <div className="min-w-0">
            <p className="text-sm font-medium text-foreground">{item.label}</p>
            {item.hint && <p className="text-xs text-muted-foreground">{item.hint}</p>}
            {item.requires && !granted.has(item.requires.key) && (
              <p className="mt-0.5 text-xs font-medium text-amber-700">Needs "{item.requires.label}" under Bills — without it this has no effect.</p>
            )}
          </div>
          <Switch
            checked={granted.has(item.key)}
            onCheckedChange={(value) => onToggle(item.key, value)}
            disabled={readOnly}
            aria-label={item.label}
            className="mt-0.5 shrink-0"
          />
        </div>
      ))}
    </div>
  );
}

type Scope = 'off' | 'today' | 'anyDay';

/** Edit Bill / Cancel Bill (ADR-232): "Any day" holds both keys, "Today's bills" the today key. */
function ScopeRow({ scope, granted, onSetKeys, readOnly }: GroupProps & { scope: ScopeSwitch }) {
  const current: Scope = granted.has(scope.anyDayKey) ? 'anyDay' : granted.has(scope.todayKey) ? 'today' : 'off';
  const options: { value: Scope; label: string }[] = [
    { value: 'off', label: 'Off' },
    { value: 'today', label: scope.todayLabel },
    { value: 'anyDay', label: scope.anyDayLabel },
  ];

  function choose(value: Scope) {
    if (value === 'off') onSetKeys([], [scope.todayKey, scope.anyDayKey]);
    else if (value === 'today') onSetKeys([scope.todayKey], [scope.anyDayKey]);
    else onSetKeys([scope.todayKey, scope.anyDayKey], []);
  }

  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border py-2.5">
      <div className="min-w-0 flex-1">
        <p className="text-sm font-medium text-foreground">{scope.label}</p>
        <p className="text-xs text-muted-foreground">{scope.hint}</p>
      </div>
      <div role="radiogroup" aria-label={scope.label} className="flex shrink-0 overflow-hidden rounded-md border border-border text-xs">
        {options.map((option) => (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={current === option.value}
            disabled={readOnly}
            onClick={() => choose(option.value)}
            className={cn(
              'px-3 py-1.5 font-medium transition-colors disabled:cursor-not-allowed',
              current === option.value ? 'bg-primary text-primary-foreground' : 'bg-background text-muted-foreground hover:bg-muted',
              readOnly && current !== option.value && 'opacity-60',
            )}
          >
            {option.label}
          </button>
        ))}
      </div>
    </div>
  );
}

function ModuleTable({ rows, granted, onToggle, readOnly }: GroupProps & { rows: readonly ModuleRow[] }) {
  return (
    <div className="overflow-x-auto rounded-lg border border-border">
      <table className="w-full text-sm">
        <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
          <tr>
            <th className="px-4 py-2.5">Module</th>
            {PERMISSION_ACTIONS.map((action) => (
              <th key={action} className="w-24 px-4 py-2.5 text-center">
                {PERMISSION_ACTION_LABELS[action]}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {rows.map((row) => (
            <tr key={row.module} className="hover:bg-muted/30">
              <td className="px-4 py-2.5 align-top">
                <p className="font-medium text-foreground">{row.label}</p>
                {row.hint && <p className="mt-0.5 text-xs text-muted-foreground">{row.hint}</p>}
                {row.extras?.map((extra) => (
                  <label key={extra.key} className="mt-2 flex items-center gap-2 text-xs font-medium text-foreground">
                    <Switch checked={granted.has(extra.key)} onCheckedChange={(value) => onToggle(extra.key, value)} disabled={readOnly} aria-label={`${row.label} — ${extra.label}`} />
                    {extra.label}
                  </label>
                ))}
              </td>
              {PERMISSION_ACTIONS.map((action) => {
                const key = row.keys[action];
                return (
                  <td key={action} className="px-4 py-2.5 text-center align-top">
                    {key ? (
                      <Switch
                        checked={granted.has(key)}
                        onCheckedChange={(value) => onToggle(key, value)}
                        disabled={readOnly}
                        aria-label={`${row.label} — ${PERMISSION_ACTION_LABELS[action]}`}
                      />
                    ) : (
                      <span className="text-muted-foreground" aria-label={`${row.label} has no ${PERMISSION_ACTION_LABELS[action]}`}>
                        —
                      </span>
                    )}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
