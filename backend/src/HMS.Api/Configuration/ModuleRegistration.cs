using HMS.Api.Provisioning;
using HMS.Modules.ActivityLog;
using HMS.Modules.Backups;
using HMS.Modules.Billing;
using HMS.Modules.Branding;
using HMS.Modules.Calendar;
using HMS.Modules.DischargeSummary;
using HMS.Modules.Documents;
using HMS.Modules.HR;
using HMS.Modules.Identity;
using HMS.Modules.IPD;
using HMS.Modules.Laboratory;
using HMS.Modules.Masters;
using HMS.Modules.Messaging;
using HMS.Modules.Notifications;
using HMS.Modules.OpdConsultation;
using HMS.Modules.Patients;
using HMS.Modules.Pharmacy;
using HMS.Modules.Platform;
using HMS.Modules.Platform.Application.Abstractions;
using HMS.Modules.Products;
using HMS.Modules.Radiology;
using HMS.Modules.Sync;
using HMS.Shared.Kernel;

namespace HMS.Api.Configuration;

/// <summary>
/// Single composition root for every module. Adding a new module means adding one
/// line here — HMS.Api is the only project allowed to know every module exists.
/// </summary>
public static class ModuleRegistration
{
    public static IServiceCollection AddHmsModules(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // HMS Multi-Tenancy Phase C's request-scoped tenant seam — registered once, here,
        // before any module (every tenant-aware hospital DbContext's registration reads it
        // via sp.GetRequiredService<ITenantContext>()). Scoped, not singleton: a fresh
        // instance per request/DI-scope is what keeps tenant selection request-safe.
        services.AddScoped<ITenantContext, TenantContext>();

        // ActivityLog is the audit sink Identity/Patients/Billing call into (IActivityLogService),
        // so it reads naturally first — DI registration order doesn't itself affect resolution.
        services.AddActivityLogModule(configuration);

        services.AddIdentityModule(configuration);
        // Documents registers before Patients only for readability here — DI registration
        // order doesn't affect resolution; Patients' PatientDocumentOwnerExistenceChecker
        // registration works the same regardless of which AddXxxModule call runs first.
        services.AddDocumentsModule(configuration);
        services.AddPatientsModule(configuration);
        services.AddBrandingModule(configuration);
        services.AddMastersModule(configuration);
        // Products depends on Masters' public service seam (classification/unit reference
        // validation), so it must register after AddMastersModule.
        services.AddProductsModule(configuration);
        services.AddHRModule(configuration);
        // Calendar depends on Masters' public service seam (Department reference
        // validation, now consolidated there — see docs/DecisionLog.md), so it must
        // register after AddMastersModule (already satisfied above).
        services.AddCalendarModule(configuration);
        // IPD depends on Masters' (Department/Consultant) and Patients' public service
        // seams for cross-module admission reference validation, so it must register
        // after both.
        services.AddIPDModule(configuration);

        // Laboratory depends on Masters' (DiagnosticService/DiagnosticPackage existence) and
        // Patients' public service seams (see HMS.Modules.Laboratory.csproj's own comment on
        // why Patients isn't a direct project reference today), so it registers after both —
        // same reasoning as IPD above. Placed immediately before Billing since Billing's own
        // InvoiceService calls into ILabOrderService (best-effort, in-process) right after an
        // invoice with a Laboratory line item is persisted — DI registration order doesn't
        // itself affect resolution (every AddXxxModule call here just adds descriptors to the
        // same collection), but this ordering reads naturally as "the thing Billing depends on
        // registers first."
        services.AddLaboratoryModule(configuration);

        // Radiology (AI X-ray analysis) reads stored images through Documents' public
        // IDocumentService seam and owns no database, so it only needs to register after
        // AddDocumentsModule (satisfied above).
        services.AddRadiologyModule(configuration);

        // Billing depends on Patients' (PatientId existence) and Masters' (Department/
        // Consultant existence) public service seams for invoice-creation validation, so it
        // must register after both — same reasoning as IPD above.
        services.AddBillingModule(configuration);

        // Pharmacy depends on Products' (Product/ProductBatch existence), Patients'
        // (PatientId existence), and now Billing's IInvoiceService (best-effort dispense
        // billing — ADR-028) public service seams, so it must register after all three —
        // same reasoning as IPD above.
        services.AddPharmacyModule(configuration);

        // DischargeSummary depends on IPD's IAdmissionService (Admission.Status/
        // FinalDiagnosis) and Patients' IPatientService public service seams for
        // cross-module reference validation, so it must register after both — same reasoning
        // as IPD above (both are already satisfied by this point). It also reads Masters'
        // IDepartmentService and OpdConsultation's IOpdConsultationService (just below) for the
        // departments' own forms (ADR-283, ADR-284); those are only resolved per request, so the order between
        // these two doesn't matter.
        services.AddDischargeSummaryModule(configuration);

        // OpdConsultation depends on Patients' IOpdQueryService (consultation header lookup +
        // the Complete transition) and Masters' IDiagnosisService/IDepartmentService/
        // IConsultantService (cross-module reference validation) public service seams, so it
        // must register after both — same reasoning as IPD above (both already satisfied by
        // this point).
        services.AddOpdConsultationModule(configuration);

        // Notifications depends on Identity's IUserService public service seam (resolving a
        // recipient's email/phone number for the background Email/Sms delivery pipeline —
        // docs/DecisionLog.md ADR-032), so it must register after AddIdentityModule
        // (satisfied at the top of this method). Placed here, after every business-domain
        // module, because INotificationService is the thing Appointments/Patients/Billing/
        // Pharmacy/IPD call into (a later phase wires the real call sites) — read naturally
        // as "the last thing every other module depends on."
        services.AddNotificationsModule(configuration);

        // Messaging depends on Notifications' public INotificationService (the new-message
        // in-app alert — docs/DecisionLog.md ADR-034), so it must register after
        // AddNotificationsModule immediately above.
        services.AddMessagingModule(configuration);

        // Platform is deliberately last and self-contained: it owns a separate physical
        // database (hms_platform via ConnectionStrings:Platform), not another schema in the
        // shared hospital database, and has no dependency on any hospital-facing module's
        // public service seam — see docs/DecisionLog.md's SaaS provisioning ADR.
        services.AddPlatformModule(configuration);

        // Implements Platform's ITenantMigrationService/ITenantProvisioner seams here (not
        // inside AddPlatformModule) because both need every module's DbContext type — see
        // each interface's own doc comment. ITenantMigrationService is registered first:
        // TenantProvisioningService now depends on it (reused for a new tenant's initial
        // migrate step, not duplicated).
        services.AddScoped<ITenantMigrationService, TenantMigrationService>();
        services.AddScoped<ITenantProvisioner, TenantProvisioningService>();

        // Backups depends on Platform's public ITenantDirectory.GetAllActiveTenantsAsync (the
        // daily job's list of what to dump), so it registers after AddPlatformModule above.
        services.AddBackupsModule(configuration);

        // Offline-first cloud sync (ADR-133). Depends on Patients' public IPatientSyncService,
        // Platform's ITenantDirectory and ActivityLog's IActivityLogService, so it registers
        // after all three. With the default Sync:Role = None it registers only its DbContexts
        // and options; nothing runs.
        services.AddSyncModule(configuration);

        // Future modules register here, e.g.:
        // services.AddAppointmentsModule(configuration);

        return services;
    }
}