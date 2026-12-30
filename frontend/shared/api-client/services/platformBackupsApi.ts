import { API_ROUTES } from '../../constants';
import type { BackupSummaryResponse, DatabaseRestoreResponse, PreviousDatabaseCopyResponse } from '../../dtos';
import type { HttpClient } from '../httpClient';

/**
 * Typed API service for the Platform module's backup surface — mirrors
 * HMS.Modules.Backups.Endpoints.PlatformBackupsController. Built on the platform-scoped
 * HttpClient instance (see PlatformHospitalsApi's own doc comment), never the hospital one.
 */
export class PlatformBackupsApi {
  constructor(private readonly client: HttpClient) {}

  /** Masters plus every active tenant's latest backup. */
  async getAll(): Promise<BackupSummaryResponse[]> {
    const response = await this.client.get<BackupSummaryResponse[]>(API_ROUTES.platformBackups.base);
    return response.data;
  }

  /** `key` is "masters" or a tenant id, as returned by getAll(). */
  async download(key: string): Promise<Blob> {
    return this.client.getBlob(API_ROUTES.platformBackups.download(key));
  }

  /** Replaces the hospital's database with an uploaded .dump backup (ADR-227). The old data is
   * kept as a previous copy; `confirmHospitalCode` must be the hospital's code. */
  async restore(tenantId: string, file: File, confirmHospitalCode: string): Promise<DatabaseRestoreResponse> {
    const formData = new FormData();
    formData.append('file', file);
    formData.append('confirmHospitalCode', confirmHospitalCode);
    const response = await this.client.postFormData<DatabaseRestoreResponse>(API_ROUTES.platformBackups.restore(tenantId), formData);
    return response.data;
  }

  /** Every active hospital's previous copies, newest first. */
  async getPreviousCopies(): Promise<PreviousDatabaseCopyResponse[]> {
    const response = await this.client.get<PreviousDatabaseCopyResponse[]>(API_ROUTES.platformBackups.previousCopies);
    return response.data;
  }

  /** Deletes one previous copy for good; `confirmName` must be its name. */
  async deletePreviousCopy(name: string, confirmName: string): Promise<void> {
    await this.client.delete(API_ROUTES.platformBackups.previousCopy(name), { query: { confirmName } });
  }
}
