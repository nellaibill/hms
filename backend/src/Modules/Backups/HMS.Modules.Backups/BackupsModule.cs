using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HMS.Modules.Backups;

/// <summary>
/// Single composition entry point for this module — mirrors every other module's
/// Add&lt;X&gt;Module convention (see BrandingModule). Deliberately has no DbContext/migration
/// of its own: a backup is a pg_dump file on disk (see IBackupStorage), not a row in any
/// database, so there is nothing here for EF Core to own. IPgDumpRunner/IBackupStorage/
/// IBackupRunner/ITenantFilesArchive are singletons (they hold no per-request state, only configuration plus
/// filesystem/process calls — the tenant is always passed in, never read from the request) —
/// safe both for the background scheduler and for the two controllers to share.
/// </summary>
public static class BackupsModule
{
    public static IServiceCollection AddBackupsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.SectionName));

        services.AddSingleton<IPgDumpRunner, PgDumpRunner>();
        services.AddSingleton<IBackupStorage, FileSystemBackupStorage>();
        services.AddSingleton<IBackupRunner, BackupRunner>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITenantFilesArchive, TenantFilesArchive>();
        services.AddHostedService<DailyBackupSchedulerService>();

        // Platform Admin → Restore (ADR-227). Scoped, because it uses the scoped
        // ITenantDirectory and IPlatformDashboardService (Migrate after the restore).
        services.AddSingleton<IPgRestoreRunner, PgRestoreRunner>();
        services.AddSingleton<IPostgresDatabaseAdmin, PostgresDatabaseAdmin>();
        services.AddScoped<IDatabaseRestoreService, DatabaseRestoreService>();

        return services;
    }
}
