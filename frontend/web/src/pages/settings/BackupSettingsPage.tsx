import { ApiError, type BackupItemResponse } from '@hms/shared';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, DatabaseBackup, DatabaseZap, Download, FolderArchive, Loader2, type LucideIcon } from 'lucide-react';
import { useState, type ReactNode } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { formatFileSize, todayIsoDate } from '@/features/documents/utils/format';
import { backupsApi } from '@/services/apiClient';

function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(url);
}

async function downloadBackup(backup: BackupItemResponse) {
  saveBlob(await backupsApi.downloadMyBackup(backup.id), `backup-${backup.id}.dump`);
}

/** "06 Dec 2026" — in India time: installHospitalTimeDisplay makes toLocale* use it (ADR-147). */
function backupDate(iso: string) {
  return new Date(iso).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
}

/** "1:00 AM" — in India time, as backupDate. */
function backupTime(iso: string) {
  return new Date(iso).toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit', hour12: true });
}

function backupDateTime(iso: string) {
  return `${backupDate(iso)}, ${backupTime(iso)}`;
}

const KIND_LABEL: Record<BackupItemResponse['kind'], string> = {
  daily: 'Daily (automatic)',
  manual: 'Taken manually',
};

async function downloadMyFiles() {
  saveBlob(await backupsApi.downloadMyFiles(), `documents-and-images-${todayIsoDate()}.zip`);
}

function pluralizeFiles(count: number) {
  return `${count.toLocaleString('en-IN')} ${count === 1 ? 'file' : 'files'}`;
}

function BackupSection({
  icon: Icon,
  title,
  children,
}: {
  icon: LucideIcon;
  title: string;
  children: ReactNode;
}) {
  return (
    <section className="flex max-w-xl flex-col gap-2">
      <h2 className="flex items-center gap-2 text-sm font-semibold text-foreground">
        <Icon className="h-4 w-4 text-muted-foreground" />
        {title}
      </h2>
      <Card>{children}</Card>
    </section>
  );
}

function LoadingRow() {
  return (
    <div className="flex items-center gap-2 text-sm text-muted-foreground">
      <Loader2 className="h-4 w-4 animate-spin" />
      Loading…
    </div>
  );
}

/**
 * The hospital's database backups (ADR-198): when the latest was taken (date and time), a "Back up
 * now" that takes one at once, and every backup the server still keeps, each downloadable.
 */
function DatabaseBackupCard() {
  const queryClient = useQueryClient();
  const { data, isPending, isError } = useQuery({
    queryKey: ['backups', 'mine', 'history'],
    queryFn: () => backupsApi.getMyHistory(),
  });
  const backUpNow = useMutation({
    mutationFn: () => backupsApi.backUpNow(),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['backups', 'mine'] }),
  });
  const [downloadingId, setDownloadingId] = useState<string | null>(null);
  const [downloadFailed, setDownloadFailed] = useState(false);

  async function download(backup: BackupItemResponse) {
    setDownloadingId(backup.id);
    setDownloadFailed(false);
    try {
      await downloadBackup(backup);
    } catch {
      setDownloadFailed(true);
    } finally {
      setDownloadingId(null);
    }
  }

  const latest = data?.backups[0];

  return (
    <BackupSection icon={DatabaseBackup} title="Database">
      <CardContent className="flex flex-col gap-3 p-4">
        {isPending && <LoadingRow />}

        {!isPending && isError && (
          <p className="text-sm text-destructive">Failed to load backup status.</p>
        )}

        {!isPending && !isError && data && (
          <>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-col gap-0.5">
                {latest ? (
                  <>
                    <span className="text-sm font-medium text-foreground">
                      Last backup: {backupDateTime(latest.takenAt)}
                    </span>
                    <span className="text-xs text-muted-foreground">
                      {formatFileSize(latest.sizeBytes)} · {KIND_LABEL[latest.kind]}
                    </span>
                  </>
                ) : (
                  <span className="text-sm text-muted-foreground">
                    No backup has been taken yet. Take one now, or wait for the daily backup at 1:00 AM IST.
                  </span>
                )}
              </div>
              <div className="flex shrink-0 gap-2">
                <Button
                  type="button"
                  className="gap-1.5"
                  disabled={backUpNow.isPending}
                  onClick={() => backUpNow.mutate()}
                >
                  {backUpNow.isPending ? (
                    <Loader2 className="h-4 w-4 animate-spin" />
                  ) : (
                    <DatabaseZap className="h-4 w-4" />
                  )}
                  {backUpNow.isPending ? 'Backing up…' : 'Back up now'}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  className="gap-1.5"
                  disabled={!latest || downloadingId !== null}
                  onClick={() => latest && download(latest)}
                >
                  {latest && downloadingId === latest.id ? (
                    <Loader2 className="h-4 w-4 animate-spin" />
                  ) : (
                    <Download className="h-4 w-4" />
                  )}
                  Download
                </Button>
              </div>
            </div>

            {backUpNow.isPending && (
              <p className="text-xs text-muted-foreground">
                Taking a backup of this hospital&rsquo;s data — this usually takes under a minute. Please keep this page open.
              </p>
            )}
            {backUpNow.isSuccess && (
              <p className="flex items-center gap-1.5 text-xs text-success">
                <CheckCircle2 className="h-3.5 w-3.5" />
                Backup taken at {backupDateTime(backUpNow.data.takenAt)}.
              </p>
            )}
            {backUpNow.isError && (
              <p className="text-xs text-destructive">
                {backUpNow.error instanceof ApiError
                  ? backUpNow.error.message
                  : 'The backup could not be taken. Please try again.'}
              </p>
            )}

            {data.backups.length > 0 && (
              <div className="flex flex-col gap-1.5 border-t pt-3">
                <span className="text-xs font-medium text-muted-foreground">
                  Backups kept on the server (last {data.retentionDays} days)
                </span>
                <ul className="flex flex-col divide-y divide-border text-xs">
                  {data.backups.map((backup) => (
                    <li key={backup.id} className="flex items-center gap-2 py-1 sm:gap-3">
                      <span className="w-[5.25rem] shrink-0 font-medium text-foreground sm:w-24">{backupDate(backup.takenAt)}</span>
                      <span className="w-14 shrink-0 text-foreground sm:w-16">{backupTime(backup.takenAt)}</span>
                      <span className="min-w-0 flex-1">
                        <Badge variant={backup.kind === 'manual' ? 'outline' : 'secondary'} className="text-[10px] font-normal">
                          {backup.kind === 'manual' ? 'Manual' : 'Daily'}
                        </Badge>
                      </span>
                      <span className="shrink-0 text-muted-foreground">{formatFileSize(backup.sizeBytes)}</span>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        className="h-7 w-7 shrink-0"
                        aria-label={`Download the backup of ${backupDateTime(backup.takenAt)}`}
                        title="Download"
                        disabled={downloadingId !== null}
                        onClick={() => download(backup)}
                      >
                        {downloadingId === backup.id ? (
                          <Loader2 className="h-3.5 w-3.5 animate-spin" />
                        ) : (
                          <Download className="h-3.5 w-3.5" />
                        )}
                      </Button>
                    </li>
                  ))}
                </ul>
              </div>
            )}

            {downloadFailed && (
              <p className="text-xs text-destructive">
                Couldn&rsquo;t download that backup — please try again.
              </p>
            )}
          </>
        )}
      </CardContent>
    </BackupSection>
  );
}

function DocumentsAndImagesCard() {
  const { data, isPending, isError } = useQuery({
    queryKey: ['backups', 'mine', 'files'],
    queryFn: () => backupsApi.getMyFiles(),
  });
  const download = useMutation({ mutationFn: downloadMyFiles });

  return (
    <BackupSection icon={FolderArchive} title="Documents & images">
      <CardContent className="flex flex-col gap-3 p-4">
        {isPending && <LoadingRow />}

        {!isPending && isError && (
          <p className="text-sm text-destructive">Failed to load the list of uploaded files.</p>
        )}

        {!isPending && !isError && data && (
          <>
            <div className="flex items-center justify-between gap-4">
              <div className="flex flex-col gap-0.5">
                {data.fileCount > 0 ? (
                  <>
                    <span className="text-sm font-medium text-foreground">
                      {pluralizeFiles(data.fileCount)}
                    </span>
                    <span className="text-xs text-muted-foreground">
                      {formatFileSize(data.totalSizeBytes)} · zipped when you download
                    </span>
                  </>
                ) : (
                  <span className="text-sm text-muted-foreground">
                    No documents or images have been uploaded yet.
                  </span>
                )}
              </div>
              <Button
                type="button"
                variant="outline"
                className="shrink-0 gap-1.5"
                disabled={data.fileCount === 0 || download.isPending}
                onClick={() => download.mutate()}
              >
                {download.isPending ? (
                  <Loader2 className="h-4 w-4 animate-spin" />
                ) : (
                  <Download className="h-4 w-4" />
                )}
                {download.isPending ? 'Preparing…' : 'Download zip'}
              </Button>
            </div>

            {data.fileCount > 0 && (
              <ul className="grid grid-cols-1 gap-x-6 gap-y-1 border-t pt-3 text-xs sm:grid-cols-2">
                {data.categories.map((category) => (
                  <li key={category.key} className="flex justify-between gap-2">
                    <span className="text-foreground">{category.label}</span>
                    <span className="text-muted-foreground">
                      {category.fileCount > 0
                        ? `${pluralizeFiles(category.fileCount)} · ${formatFileSize(category.sizeBytes)}`
                        : '—'}
                    </span>
                  </li>
                ))}
              </ul>
            )}

            {download.isError && (
              <p className="text-xs text-destructive">
                Couldn’t prepare the zip — please try again.
              </p>
            )}
          </>
        )}
      </CardContent>
    </BackupSection>
  );
}

export default function BackupSettingsPage() {
  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={DatabaseBackup}
        title="Backup"
        subtitle="A full backup of this hospital's data is taken automatically every day at 1:00 AM IST, and you can take one yourself at any time with Back up now. Download any kept backup, or a zip of every uploaded document and image, here."
        backTo="/admin/settings"
        backLabel="Back to settings"
      />

      <div className="flex flex-1 flex-col gap-6 p-6 lg:p-8">
        <DatabaseBackupCard />
        <DocumentsAndImagesCard />
      </div>
    </div>
  );
}
