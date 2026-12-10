/**
 * ADR-241: the HR hub's cards, each one a role can be shown or not (Roles page → HR), kept among
 * the role's hidden menus (ADR-128) as "/admin/hr#<card>". Turning a group off hides all its cards.
 */
export const HR_CARD_GROUPS = [
  {
    title: 'Employee Management',
    cards: [
      { key: 'employees', label: 'Employees', path: '/admin/hr/employees' },
      { key: 'attendance', label: 'Attendance', path: '/admin/hr/attendance' },
      { key: 'leave-requests', label: 'Leave Requests', path: '/admin/hr/leave-requests' },
      { key: 'leave-types', label: 'Leave Types', path: '/admin/hr/leave-types' },
      { key: 'departments', label: 'Departments' },
      { key: 'designations', label: 'Designations' },
    ],
  },
  {
    title: 'Duty Roster',
    cards: [
      { key: 'shifts', label: 'Shift Management', path: '/admin/hr/shifts' },
      { key: 'staff-availability', label: 'Staff Availability', path: '/admin/hr/staff-availability' },
      { key: 'weekly-rosters', label: 'Weekly Roster', path: '/admin/hr/weekly-rosters' },
      { key: 'shift-assignments', label: 'Shift Assignments', path: '/admin/hr/shift-assignments' },
      { key: 'shift-swap-requests', label: 'Shift Swap Requests', path: '/admin/hr/shift-swap-requests' },
      { key: 'monthly-calendar', label: 'Monthly Calendar', path: '/admin/hr/monthly-calendar' },
    ],
  },
] as const;

export function hrCardMenuKey(cardKey: string): string {
  return `/admin/hr#${cardKey}`;
}

/** Every HR card's hidden-menu key, for the Roles page. */
export const ALL_HR_CARD_MENU_KEYS: readonly string[] = HR_CARD_GROUPS.flatMap((group) => group.cards.map((card) => hrCardMenuKey(card.key)));

/** The hidden HR card whose pages this address is under, if any (Departments and Designations
 * open Hospital Reference Data, which has its own switches). */
export function hiddenHrCardFor(pathname: string, hiddenMenus: readonly string[]): string | undefined {
  for (const group of HR_CARD_GROUPS) {
    for (const card of group.cards) {
      if ('path' in card && (pathname === card.path || pathname.startsWith(card.path + '/')) && hiddenMenus.includes(hrCardMenuKey(card.key))) return card.key;
    }
  }
  return undefined;
}
