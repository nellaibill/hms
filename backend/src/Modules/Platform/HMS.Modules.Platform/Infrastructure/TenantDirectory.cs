using HMS.Modules.Platform.Application.Abstractions;
using HMS.Modules.Platform.Contracts;
using HMS.Modules.Platform.Domain;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HMS.Modules.Platform.Infrastructure;

/// <summary>
/// Implements <see cref="ITenantDirectory"/> against this module's own Tenant aggregate.
/// Builds each tenant's connection string from ConnectionStrings:Default (the same
/// Postgres user/host/port every hospital request already used pre-Phase-C — no new
/// credentials, per the "keep current PostgreSQL deployment" constraint) with only the
/// Database swapped to the tenant's own — the same technique
/// HMS.Api.Provisioning.TenantProvisioningService.BuildTenantConnectionString already uses
/// against ConnectionStrings:PlatformAdmin for CREATE/DROP DATABASE.
/// </summary>
internal sealed class TenantDirectory : ITenantDirectory
{
    private readonly ITenantRepository _tenantRepository;
    private readonly ITenantFeatureRepository _featureRepository;
    private readonly string _baseConnectionString;

    public TenantDirectory(ITenantRepository tenantRepository, ITenantFeatureRepository featureRepository, IConfiguration configuration)
    {
        _tenantRepository = tenantRepository;
        _featureRepository = featureRepository;
        _baseConnectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
    }

    public async Task<TenantInfo?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken);
        return tenant is null ? null : await ToTenantInfoAsync(tenant, cancellationToken);
    }

    public async Task<TenantInfo?> FindByHospitalCodeAsync(string hospitalCode, CancellationToken cancellationToken)
    {
        var tenant = await _tenantRepository.GetByHospitalCodeAsync(hospitalCode, cancellationToken);
        return tenant is null ? null : await ToTenantInfoAsync(tenant, cancellationToken);
    }

    public async Task<IReadOnlyList<TenantInfo>> GetAllActiveTenantsAsync(CancellationToken cancellationToken)
    {
        var tenants = await _tenantRepository.GetAllActiveAsync(cancellationToken);
        var result = new List<TenantInfo>(tenants.Count);
        foreach (var tenant in tenants)
        {
            result.Add(await ToTenantInfoAsync(tenant, cancellationToken));
        }
        return result;
    }

    private async Task<TenantInfo> ToTenantInfoAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_baseConnectionString) { Database = tenant.DatabaseName };

        // Modules and sub-features the tenant can actually use (ADR-145) — see
        // FeatureCatalog.ResolveEffective. A tenant with no platform.tenant_features rows yet
        // (provisioned before this table existed) still gets every module, and a sub-feature
        // with no row is on unless the catalog lists it as off by default (ADR-287).
        var features = await _featureRepository.GetByTenantIdAsync(tenant.Id, cancellationToken);
        var enabledFeatures = FeatureCatalog.ResolveEffective(features.Select(f => (f.FeatureKey, f.IsEnabled)).ToList());

        return new TenantInfo(tenant.Id, tenant.HospitalCode, tenant.DatabaseName, builder.ConnectionString, tenant.Status == TenantStatus.Active, tenant.EnabledModules, enabledFeatures);
    }
}
