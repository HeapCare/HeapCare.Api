using HeapCare.Application.Assets;
using HeapCare.Application.Appointments;
using HeapCare.Application.Auditing;
using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.Facilities;
using HeapCare.Application.DiagnosticsAcute;
using HeapCare.Application.Wave3;
using HeapCare.Application.Wave4;
using HeapCare.Application.Governance;
using HeapCare.Application.Identity;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Nursing;
using HeapCare.Application.Patients;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Procurement;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Assets;
using HeapCare.Infrastructure.Appointments;
using HeapCare.Infrastructure.Auditing;
using HeapCare.Infrastructure.Billing;
using HeapCare.Infrastructure.Clinical;
using HeapCare.Infrastructure.DiagnosticsAcute;
using HeapCare.Infrastructure.Wave3;
using HeapCare.Infrastructure.Wave4;
using HeapCare.Infrastructure.Facilities;
using HeapCare.Infrastructure.Governance;
using HeapCare.Infrastructure.Inpatient;
using HeapCare.Infrastructure.Memberships;
using HeapCare.Infrastructure.Notifications;
using HeapCare.Infrastructure.Nursing;
using HeapCare.Infrastructure.Identity;
using HeapCare.Infrastructure.Patients;
using HeapCare.Infrastructure.Payments;
using HeapCare.Infrastructure.Pharmacy;
using HeapCare.Infrastructure.Procurement;
using HeapCare.Infrastructure.Staff;
using HeapCare.Infrastructure.Persistence;
using HeapCare.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("HeapCare") ?? configuration.GetConnectionString("CompileCare");
        services.AddDbContext<HeapCareDbContext>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connectionString))
                options.UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsAssembly(typeof(HeapCareDbContext).Assembly.FullName));
        });

        if (!string.IsNullOrWhiteSpace(connectionString))
            services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        services.AddScoped<ITenantMembershipReader, TenantMembershipReader>();
        services.AddScoped<ITenantPermissionContext, TenantPermissionContext>();
        services.AddScoped<ITenantRoleAdministrationService, TenantRoleAdministrationService>();
        services.AddScoped<IPlatformOperatorReader, PlatformOperatorReader>();
        services.AddScoped<IPlatformOperatorBootstrapService, PlatformOperatorBootstrapService>();
        services.AddScoped<ITenantRegistryService, TenantRegistryService>();
        services.AddScoped<ITenantMembershipAdministrationService, TenantMembershipAdministrationService>();
        services.AddScoped<ITenantInvitationService, TenantInvitationService>();
        services.AddOptions<GmailInvitationOptions>()
            .Bind(configuration.GetSection(GmailInvitationOptions.SectionName));
        services.AddOptions<ZohoMailOptions>()
            .Bind(configuration.GetSection(ZohoMailOptions.SectionName));
        if (configuration.GetValue<bool>("ZohoMail:Enabled"))
        {
            services.AddHttpClient<ITenantInvitationEmailSender, ZohoMailInvitationEmailSender>();
        }
        else
        {
            services.AddHttpClient<ITenantInvitationEmailSender, GmailInvitationEmailSender>();
        }
        services.AddOptions<TenantInvitationOptions>()
            .Bind(configuration.GetSection(TenantInvitationOptions.SectionName))
            .Validate(options => options.DefaultExpiryDays > 0 &&
                             options.MaximumExpiryDays >= options.DefaultExpiryDays &&
                             options.MaximumExpiryDays <= 30,
                "Tenant invitation expiry settings must be positive and no greater than 30 days.")
            .ValidateOnStart();
        services.AddOptions<KeycloakAdminOptions>()
            .Bind(configuration.GetSection(KeycloakAdminOptions.SectionName))
            .Configure(options =>
            {
                options.ExpectedIssuer = configuration["Authentication:Authority"] ?? string.Empty;
            })
            .Validate(options =>
                !options.Enabled ||
                (Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _) &&
                 !string.IsNullOrWhiteSpace(options.Realm) &&
                 !string.IsNullOrWhiteSpace(options.AdminUsername) &&
                 !string.IsNullOrWhiteSpace(options.AdminPassword) &&
                 Uri.TryCreate(options.ExpectedIssuer, UriKind.Absolute, out _)),
                "Enabled Keycloak administration requires an absolute base URL, realm, admin credentials and the validated OIDC authority.")
            .ValidateOnStart();
        services.AddHttpClient<IIdentityProviderAdministration, KeycloakIdentityProviderAdministration>();
        services.AddScoped<IInvitedUserProvisioner>(sp =>
            (IInvitedUserProvisioner)sp.GetRequiredService<IIdentityProviderAdministration>());
        services.AddScoped<IPasswordResetIdentityLookup>(sp =>
            (IPasswordResetIdentityLookup)sp.GetRequiredService<IIdentityProviderAdministration>());
        services.AddSingleton<IPasswordResetTokenService, PasswordResetTokenService>();
        services.AddScoped<IPatientService, PatientService>();
        services.AddScoped<IPatientDuplicateDetectionService, PatientDuplicateDetectionService>();
        services.AddScoped<IPatientIdentifierService, PatientIdentifierService>();
        services.AddHttpContextAccessor();
        services.AddScoped<IStaffManagementService, StaffManagementService>();
        services.AddScoped<IClinicianIdentityService, ClinicianIdentityService>();
        services.AddScoped<IClinicalPrivilegeAuthorizationService, ClinicalPrivilegeAuthorizationService>();
        services.AddScoped<IAppointmentSchedulingService, AppointmentSchedulingService>();
        services.AddScoped<IAuditEventQueryService, AuditEventQueryService>();
        services.AddScoped<IAppointmentQueueService, AppointmentQueueService>();
        services.AddScoped<IOpdEncounterService, OpdEncounterService>();
        services.AddScoped<IOpdPrescriptionService, OpdPrescriptionService>();
        services.AddScoped<IPharmacyService, PharmacyService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IInpatientService, InpatientService>();
        services.AddScoped<IInpatientBedBoardService, InpatientBedBoardService>();
        services.AddScoped<IInpatientBedLifecycleService, InpatientBedLifecycleService>();
        services.AddScoped<IInpatientAdmissionRequestService, InpatientAdmissionRequestService>();
        services.AddScoped<IPatientChartService, PatientChartService>();
        services.AddScoped<INursingService, NursingService>();
        services.AddScoped<IInpatientBedBoardService, InpatientBedBoardService>();
        services.AddScoped<IInpatientAdmissionRequestService, InpatientAdmissionRequestService>();
        services.AddScoped<FacilityService>();
        services.AddScoped<IHospitalService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IDepartmentService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IWardService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IRoomService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IBedService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IFacilityService>(sp => sp.GetRequiredService<FacilityService>());
        services.AddScoped<IFacilitySiteService, FacilitySiteService>();
        services.AddScoped<IHospitalAssetService, HospitalAssetService>();
        services.AddScoped<IFacilityOpsService, FacilityOpsService>();
        services.AddScoped<IGovernanceAndSecurityService, GovernanceAndSecurityService>();
        services.AddScoped<IDiagnosticsAndAcuteService, DiagnosticsAndAcuteService>();
        services.AddScoped<IWave3PlatformService, Wave3PlatformService>();
        services.AddScoped<IPreCommercialGovernanceService, PreCommercialGovernanceService>();
        services.AddScoped<IKeyManagementService, LocalDevKeyManagementService>();
        services.AddScoped<IWave4EcosystemService, Wave4EcosystemService>();
        services.AddScoped<IHospitalVendorService, HospitalVendorService>();
        services.AddScoped<IProcurementRequisitionService, ProcurementRequisitionService>();
        services.AddScoped<IProcurementQuotationService, ProcurementQuotationService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<IGoodsReceiptService, GoodsReceiptService>();
        services.AddScoped<IStoreInventoryService, StoreInventoryService>();
        services.AddScoped<IProcurementAuditService, StoreInventoryService>();
        services.AddOptions<WhatsAppOptions>()
            .Bind(configuration.GetSection(WhatsAppOptions.SectionName));
        services.AddHttpClient<IWhatsAppNotificationSender, MetaWhatsAppCloudApiSender>();
        services.AddOptions<RazorpayOptions>()
            .Bind(configuration.GetSection(RazorpayOptions.SectionName));
        services.AddScoped<IRazorpayOrderClient, DisabledRazorpayOrderClient>();
        return services;
    }
}
