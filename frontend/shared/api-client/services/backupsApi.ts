import { API_ROUTES } from '../../constants';
import type {
  BackupItemResponse,
  BackupSummaryResponse,
  TenantBackupHistoryResponse,
  TenantFilesSummaryResponse,
} from '../../dtos';
import type { HttpClient } from '../httpClient';

/**
 * Typed API service for a hospital's own backup — mirrors
 * HMS.Modules.Backups.Endpoints.TenantBackupsController. Built on the tenant-scoped
 * `httpClient`, never the Platform one — there is no way to name a different tenant here, by
 * design (see that controller's own doc comment).
 */
export class BackupsApi {
  constructor(private readonly client: HttpClient) {}

  async getMine(): Promise<BackupSummaryResponse> {
    const response = await this.client.get<BackupSummaryResponse>(API_ROUTES.backups.mine);
    return response.data;
  }

  async downloadMine(): Promise<Blob> {
    return this.client.getBlob(API_ROUTES.backups.mineDownload);
  }

  /** Every backup the server keeps for this hospital, newest first (ADR-198). */
  async getMyHistory(): Promise<TenantBackupHistoryResponse> {
    const response = await this.client.get<TenantBackupHistoryResponse>(
      API_ROUTES.backups.mineHistory,
    );
    return response.data;
  }

  /** Takes a backup now and resolves once it is written — usually seconds, longer for a large
   * hospital, so callers should show a busy state. 409 when a backup is already running. */
  async backUpNow(): Promise<BackupItemResponse> {
    const response = await this.client.post<BackupItemResponse>(API_ROUTES.backups.mine);
    return response.data;
  }

  async downloadMyBackup(backupId: string): Promise<Blob> {
    return this.client.getBlob(API_ROUTES.backups.mineHistoryDownload(backupId));
  }

  async getMyFiles(): Promise<TenantFilesSummaryResponse> {
    const response = await this.client.get<TenantFilesSummaryResponse>(
      API_ROUTES.backups.mineFiles,
    );
    return response.data;
  }

  /** The zip is built on the server at request time, so this can take a while for a hospital
   * with many uploads — callers should show a busy state until it resolves. */
  async downloadMyFiles(): Promise<Blob> {
    return this.client.getBlob(API_ROUTES.backups.mineFilesDownload);
  }
}
