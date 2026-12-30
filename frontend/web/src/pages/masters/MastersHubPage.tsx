import { ApiError } from '@hms/shared';
import { useQueries, useQuery } from '@tanstack/react-query';
import { ArrowRight, Building2, Database, ListTree, Tags, Users, type LucideIcon } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { Card, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Switch } from '@/components/ui/switch';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useToast } from '@/components/ui/toast-context';
import { useAuth } from '@/features/auth/AuthContext';
import { ALL_REFERENCE_DATA_SWITCHES, REFERENCE_DATA_SWITCHES, referenceDataSwitchFor } from '@/features/auth/superAdminSwitches';
import { useUpdateReceptionistAccessMutation } from '@/features/branding/hooks/useBrandingMutations';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { employeesQueryKey } from '@/features/employees';
import { getAllMasterConfigs, getMasterStore, MASTER_SECTIONS } from '@/features/masters';
import { employeesApi } from '@/services/apiClient';

// Diagnostic Tests is superseded by Central Laboratory's own Categories/Services/Packages/
// External Labs screens (frontend/web/src/pages/diagnostics/) — every Laboratory/Radiology row
// has been migrated there and deactivated. Excluded from this hub only; the config/store stays
// registered in Masters' registry.ts since Procedure Billing still reads it (useDiagnosticTestServices).
const HIDDEN_FROM_HUB = new Set(['diagnosticTest']);

interface StaticReferenceCard {
  key: string;
  label: string;
  description: string;
  icon: LucideIcon;
  path: string;
  /** What a Receptionist reads instead (ADR-176), where their view of the page differs. */
  receptionistDescription?: string;
}

// The Laboratory/Radiology test catalog (HMS.Modules.Masters' Diagnostic* entities) — bespoke
// hand-written pages, not the generic MasterEntityConfig engine every other card below is driven
// from, so they're listed here as static cards rather than through getAllMasterConfigs(). Lives
// under the 'Hospital Reference Data' section since it's reference data both Laboratory and
// Radiology billing read, not a Central Laboratory-only concern — see
// CentralLaboratoryHubPage.tsx's own note on why its old "Browse" cards moved here. Routes stay
// under '/diagnostics/lab/...' and keep their existing feature/permission route guards
// (routes.tsx's diagnosticsRoutes) — only the entry point moved.
const diagnosticCatalogCards: StaticReferenceCard[] = [
  {
    key: 'price-list',
    label: 'Price List',
    description: 'Every billable service — lab tests, packages, radiology, procedures, consultations — with its price, doctor’s share, running cost and profit. Add and edit them here.',
    // ADR-174: a Receptionist sees the price and the doctor's share only, read-only.
    receptionistDescription: 'Every billable service — lab tests, packages, radiology, procedures, consultations — with its price and the doctor’s share.',
    icon: Tags,
    path: '/diagnostics/price-list',
  },
  { key: 'diagnostic-categories', label: 'Diagnostic Categories', description: 'Test categories used to organize the Laboratory/Radiology service catalog.', icon: ListTree, path: '/diagnostics/lab/categories' },
  { key: 'diagnostic-external-labs', label: 'External Labs', description: 'Providers tests are outsourced to.', icon: Building2, path: '/diagnostics/lab/external-labs' },
];

// Employees aren't a MasterEntityConfig either (HMS.Modules.HR's own pages), but sit in the HR
// tab beside Designations so staff — and, with ADR-108, their logins — are managed from one
// place. Still reachable from the HR hub too; routes and their HR feature/permission guards
// (routes.tsx's hrRoutes) are unchanged, so the card only shows to users who can open it.
const EMPLOYEE_COUNT_QUERY = { page: 1, pageSize: 1 };

/** One card on the hub — a Masters entity, Employees, or a diagnostic catalog page. Its key is
 * what the Receptionist switch stores (ADR-176). */
interface HubCard {
  key: string;
  icon: LucideIcon;
  label: string;
  description: string;
  path: string;
  count?: number;
  showCount?: boolean;
}

/** The Super Admin's "Receptionist can see" switch on a card (ADR-176). */
interface ReceptionistSwitch {
  checked: boolean;
  disabled: boolean;
  onChange: (on: boolean) => void;
}

function ReferenceDataCard({ card, receptionistSwitch }: { card: HubCard; receptionistSwitch?: ReceptionistSwitch }) {
  const { icon: Icon, label, description, path, count, showCount = false } = card;
  const header = (
    <CardHeader>
      <div className="flex items-center justify-between">
        <span className="flex h-9 w-9 items-center justify-center rounded-md bg-primary/10 text-primary">
          <Icon className="h-4.5 w-4.5" />
        </span>
        <div className="flex items-center gap-2">
          {showCount && (
            <span className="rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium text-muted-foreground">
              {count === undefined ? '…' : `${count} record${count === 1 ? '' : 's'}`}
            </span>
          )}
          <ArrowRight className="h-4 w-4 text-muted-foreground" />
        </div>
      </div>
      <CardTitle className="text-base">{label}</CardTitle>
      <CardDescription>{description}</CardDescription>
    </CardHeader>
  );

  if (!receptionistSwitch) {
    return (
      <Link to={path} className="block">
        <Card className="h-full transition-all hover:border-primary/40 hover:bg-accent/40 hover:shadow-soft-lg">{header}</Card>
      </Link>
    );
  }

  // The switch sits below the link, not inside it, so turning it doesn't open the page.
  const switchId = `receptionist-sees-${card.key}`;
  return (
    <Card className="flex h-full flex-col transition-all hover:border-primary/40 hover:shadow-soft-lg">
      <Link to={path} className="block flex-1 rounded-t-lg hover:bg-accent/40">
        {header}
      </Link>
      <div className="flex items-center justify-between gap-3 border-t border-border px-6 py-2.5">
        <label htmlFor={switchId} className="cursor-pointer text-xs font-medium text-muted-foreground">
          Receptionist can see
        </label>
        <Switch
          id={switchId}
          checked={receptionistSwitch.checked}
          onCheckedChange={receptionistSwitch.onChange}
          disabled={receptionistSwitch.disabled}
          aria-label={`Show ${label} to the Receptionist`}
        />
      </div>
    </Card>
  );
}

/**
 * Settings → Hospital Reference Data. The Super Admin sees every card, each with a
 * "Receptionist can see" switch (ADR-176); a Receptionist's sign-in sees only the cards switched
 * on, and gets Settings in the sidebar once any is. Each card still follows its own feature and
 * permission, so a card the Receptionist's role can't open stays hidden even when switched on.
 */
export default function MastersHubPage() {
  const { hasFeature, hasPermission, user } = useAuth();
  const isSuperAdmin = user?.role === 'superAdmin';
  const { data: branding, isPending: brandingPending } = useBrandingQuery();
  const shownToReceptionist = branding?.receptionistAccess.visibleReferenceData ?? [];
  // ADR-240: another role sees each card whose switch it holds (Roles → Settings).
  const seesEveryCard = isSuperAdmin;
  const hasAnySwitch = ALL_REFERENCE_DATA_SWITCHES.some((key) => hasPermission(key));
  const isShown = (key: string, section?: string) => {
    const switchKey = referenceDataSwitchFor(key, section);
    return seesEveryCard || (switchKey !== undefined && hasPermission(switchKey)) || shownToReceptionist.includes(key);
  };

  const configs = getAllMasterConfigs().filter((config) => !HIDDEN_FROM_HUB.has(config.key) && isShown(config.key, config.section));
  const [activeSection, setActiveSection] = useState<string>(MASTER_SECTIONS[0]);

  // Cheap per-entity count for the hub cards below — only meta.totalCount is needed, so a
  // pageSize of 1 keeps this to 16 lightweight requests instead of fetching every record.
  const countQueries = useQueries({
    queries: configs.map((config) => ({
      queryKey: ['masters', config.key, 'count'],
      queryFn: () => getMasterStore(config.key)?.list({ page: 1, pageSize: 1 }),
    })),
  });
  const countByKey = new Map(configs.map((config, index) => [config.key, countQueries[index].data?.meta.totalCount]));

  // "hr.employees" (ADR-145) is only ever on while "hr" itself is.
  const canSeeEmployees = hasFeature('hr.employees') && hasPermission('workforce-admin.view') && isShown('employees');
  const canSeeDiagnosticCatalog = hasFeature('central-laboratory') && hasPermission('diagnostics.view');
  // Same query key as the HR hub's own Employees count, so the two share one cached request.
  const employeesCount = useQuery({
    queryKey: employeesQueryKey(EMPLOYEE_COUNT_QUERY),
    queryFn: () => employeesApi.getEmployees(EMPLOYEE_COUNT_QUERY),
    enabled: canSeeEmployees,
  });

  function cardsIn(section: string): HubCard[] {
    const cards: HubCard[] = [];
    if (section === 'HR' && canSeeEmployees) {
      cards.push({
        key: 'employees',
        icon: Users,
        label: 'Employees',
        description: "Staff directory — profiles, department/designation, status, and each person's login access.",
        path: '/admin/hr/employees',
        count: employeesCount.data?.meta.totalCount,
        showCount: true,
      });
    }
    for (const config of configs.filter((candidate) => candidate.section === section)) {
      cards.push({
        key: config.key,
        icon: config.icon,
        label: config.labelPlural,
        description: config.description,
        path: `/admin/masters/${config.key}`,
        count: countByKey.get(config.key),
        showCount: true,
      });
    }
    // Same feature and permission as their routes (routes.tsx's diagnosticsRoutes), so a
    // hospital without Central Laboratory isn't shown cards that only open "not available".
    if (section === 'Hospital Reference Data' && canSeeDiagnosticCatalog) {
      for (const card of diagnosticCatalogCards.filter((candidate) => isShown(candidate.key))) {
        const fullDescription = seesEveryCard || hasPermission(REFERENCE_DATA_SWITCHES['price-list']);
        const description = !fullDescription && card.receptionistDescription ? card.receptionistDescription : card.description;
        cards.push({ key: card.key, icon: card.icon, label: card.label, description, path: card.path });
      }
    }
    return cards;
  }

  // A Receptionist sees only the tabs that hold a card switched on for them.
  const sections = MASTER_SECTIONS.filter((section) => seesEveryCard || cardsIn(section).length > 0);
  const selectedSection = sections.includes(activeSection) ? activeSection : (sections[0] ?? MASTER_SECTIONS[0]);

  const { toast } = useToast();
  const receptionistMutation = useUpdateReceptionistAccessMutation();
  const canChangeReceptionistAccess = isSuperAdmin && hasPermission('identity-administration.edit');

  function setShownToReceptionist(card: HubCard, on: boolean) {
    const next = on ? [...shownToReceptionist, card.key] : shownToReceptionist.filter((key) => key !== card.key);
    receptionistMutation.mutate(next, {
      onSuccess: () =>
        toast({ title: on ? `${card.label} is now shown to the Receptionist` : `${card.label} is now hidden from the Receptionist`, variant: 'success' }),
      onError: (error) =>
        toast({
          title: 'Could not change what the Receptionist sees',
          description: error instanceof ApiError ? error.message : 'Something went wrong. Please try again.',
          variant: 'error',
        }),
    });
  }

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Database}
        title="Hospital Reference Data"
        subtitle={
          seesEveryCard || hasAnySwitch
            ? 'Reference data grouped by the module that owns it — Hospital, HR, Pharmacy & Inventory, and Finance.'
            : 'The reference data the Super Admin has shown to the Receptionist.'
        }
        backTo="/admin/settings"
        backLabel="Back to settings"
      />

      <div className="flex flex-1 flex-col gap-6 p-6 lg:p-8">
        {isSuperAdmin && (
          <p className="text-sm text-muted-foreground">
            Switch on <span className="font-medium text-foreground">Receptionist can see</span> to show a card to the Receptionist&apos;s sign-in
            under Settings. With none on, the Receptionist doesn&apos;t get Settings at all. The Price List shows them prices and doctor&apos;s
            shares only.
          </p>
        )}

        {/* Tabs are the primary nav here, not an add-on filter — selecting one shows only that
            module's masters, rather than every section stacked one under another. */}
        <Tabs value={selectedSection} onValueChange={setActiveSection}>
          <TabsList>
            {sections.map((section) => (
              <TabsTrigger key={section} value={section}>
                {section}
              </TabsTrigger>
            ))}
          </TabsList>

          {sections.map((section) => {
            const cards = cardsIn(section);
            return (
              <TabsContent key={section} value={section} className="pt-4">
                {cards.length === 0 ? (
                  <p className="text-sm text-muted-foreground">No reference data in this section yet.</p>
                ) : (
                  <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
                    {cards.map((card) => (
                      <ReferenceDataCard
                        key={card.key}
                        card={card}
                        receptionistSwitch={
                          isSuperAdmin
                            ? {
                                checked: shownToReceptionist.includes(card.key),
                                disabled: !canChangeReceptionistAccess || brandingPending || receptionistMutation.isPending,
                                onChange: (on) => setShownToReceptionist(card, on),
                              }
                            : undefined
                        }
                      />
                    ))}
                  </div>
                )}
              </TabsContent>
            );
          })}
        </Tabs>
      </div>
    </div>
  );
}
