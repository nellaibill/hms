/** Mirrors HMS.Modules.Backups.Contracts.BackupSummaryResponse. */
export interface BackupSummaryResponse {
  key: string;
  label: string;
  /** ISO date string (yyyy-MM-dd), or null when no backup has run for this key yet. */
  lastBackupDate: string | null;
  /** When the latest backup was taken — ISO date-time in India time (+05:30), ADR-198. */
  lastBackupAt: string | null;
  sizeBytes: number | null;
  isAvailable: boolean;
}

/** "daily" — the 1:00 AM run; "manual" — a Super Admin's "Back up now" (ADR-198). */
export type BackupKind = 'daily' | 'manual';

/** Mirrors HMS.Modules.Backups.Contracts.BackupItemResponse — one backup the server keeps.
 * `id` names it for its download; `takenAt` is an ISO date-time in India time (+05:30). */
export interface BackupItemResponse {
  id: string;
  takenAt: string;
  kind: BackupKind;
  sizeBytes: number;
}

/** Mirrors HMS.Modules.Backups.Contracts.TenantBackupHistoryResponse — every backup kept for the
 * caller's hospital, newest first, and how many days they are kept. */
export interface TenantBackupHistoryResponse {
  retentionDays: number;
  backups: BackupItemResponse[];
}

/** Mirrors HMS.Modules.Backups.Contracts.TenantFileCategoryResponse. `key` is also this kind's
 * top-level folder name inside the zip. */
export interface TenantFileCategoryResponse {
  key: string;
  label: string;
  fileCount: number;
  sizeBytes: number;
}

/** Mirrors HMS.Modules.Backups.Contracts.TenantFilesSummaryResponse — what the documents &
 * images zip would contain right now. */
export interface TenantFilesSummaryResponse {
  fileCount: number;
  totalSizeBytes: number;
  categories: TenantFileCategoryResponse[];
}
