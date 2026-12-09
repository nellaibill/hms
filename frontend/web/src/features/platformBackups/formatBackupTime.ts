/** "06 Dec 2026, 1:00 AM" in India time (installHospitalTimeDisplay, ADR-147) — ADR-198. */
export function formatBackupTime(iso: string) {
  const date = new Date(iso);
  const day = date.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  const time = date.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit', hour12: true });
  return `${day}, ${time}`;
}
