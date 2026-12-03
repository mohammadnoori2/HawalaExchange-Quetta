using AutoMapper;
using HawalaExchange.Application.DTOs;
using HawalaExchange.Application.Interfaces;
using HawalaExchange.Application.Interfaces.Services;
using HawalaExchange.Application.Services;
using HawalaExchange.Domain.Entities;
using HawalaExchange.Infrastructure.Data;
using HawalaExchange.Infrastructure.Services;
using HawalaExchange.Web.Components;
using HawalaExchange.Web.Components.Account;
using HawalaExchange.Web.Services;
using HawalaSystem.Mappings;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(TunnelProxy.Configure);

        var numericCulture = CultureInfo.GetCultureInfo("en-US");
        var uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.DefaultThreadCurrentCulture = numericCulture;
        builder.Services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(numericCulture, uiCulture);
            options.SupportedCultures = [numericCulture];
            options.SupportedUICultures = [uiCulture];
            // Amounts and counts use English digits and separators for every request
            // and Blazor circuit, independently of the browser's preferred language.
            options.RequestCultureProviders.Clear();
        });

        var configuredKeyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
        var keyRingPath = string.IsNullOrWhiteSpace(configuredKeyRingPath)
            ? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtectionKeys")
            : Path.IsPathRooted(configuredKeyRingPath)
                ? configuredKeyRingPath
                : Path.Combine(builder.Environment.ContentRootPath, configuredKeyRingPath);
        Directory.CreateDirectory(keyRingPath);
        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath))
            .SetApplicationName("HawalaExchange.Quetta");

        // ============================================================
        // 1. Add services to the container
        // ============================================================
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();
        // [ValidateAntiForgeryToken] is an MVC ViewFeatures filter. AddControllers
        // alone omits its registration, even when antiforgery middleware is enabled.
        builder.Services.AddControllersWithViews();
        builder.Services.AddScoped<HawalaExchange.Web.Services.IAppearancePreferenceStore, HawalaExchange.Web.Services.AppearancePreferenceStore>();

        // ============================================================
        // 2. Database Context
        // ============================================================
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
            DatabaseProvider.Configure(options, builder.Configuration));

        builder.Services.AddOptions<DatabaseBackupOptions>()
            .Bind(builder.Configuration.GetSection("DatabaseBackup"))
            .PostConfigure(options =>
            {
                options.Directory = Path.GetFullPath(options.Directory, builder.Environment.ContentRootPath);
                var webRoot = Path.GetFullPath(builder.Environment.WebRootPath
                    ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot"));
                var relative = Path.GetRelativePath(webRoot, options.Directory);
                if (relative == "." || (!Path.IsPathRooted(relative) && relative != ".."
                    && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
                    throw new InvalidOperationException("Database backups must be stored outside wwwroot.");
                _ = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId);
            })
            .ValidateOnStart();
        builder.Services.AddSingleton<IDatabaseBackupRunner, DatabaseBackupRunner>();
        builder.Services.AddSingleton<IDatabaseBackupArchiver, DatabaseBackupArchiver>();
        builder.Services.AddHostedService<DatabaseBackupWorker>();

        // ============================================================
        // 3. Identity Configuration
        // ============================================================
        builder.Services.AddIdentity<ApplicationUser, IdentityRole<long>>(options =>
        {
            // Password settings
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 6;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;

            // Lockout settings
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;

            // User settings
            // نام‌های محلی می‌توانند فارسی باشند و نام canonical شامل ':' است.
            options.User.AllowedUserNameCharacters = null;
            // ایمیل و نام کاربری محلی فقط در محدوده هر صرافی یکتا هستند.
            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedAccount = false;
        })
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

        builder.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = ".HawalaExchange.Quetta.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromDays(30);
            options.SlidingExpiration = true;
            options.Events.OnSigningIn = ImpersonationIdentity.SigningInAsync;
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/AccessDenied";
        });

        // ============================================================
        // 4. Authentication & Authorization
        // ============================================================
        // ✅ حذف AddAuthentication اضافی - فقط از Identity استفاده کنید
        // ❌ builder.Services.AddAuthentication(...) را حذف کنید

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("PlatformImpersonate",policy=>policy.RequireAuthenticatedUser().RequireClaim("platform_user","true").RequireRole(PlatformRoles.Privileged));
            options.AddPolicy("PlatformAccess", policy => policy
                .RequireClaim("platform_user", "true")
                .RequireRole(PlatformRoles.All));
            options.AddPolicy("PlatformWrite", policy => policy
                .RequireClaim("platform_user", "true")
                .RequireRole(PlatformRoles.Writers));
            options.AddPolicy("PlatformBilling", policy => policy
                .RequireClaim("platform_user", "true")
                .RequireRole(PlatformRoles.Billing));
            options.AddPolicy("PlatformAudit", policy => policy
                .RequireClaim("platform_user", "true")
                .RequireRole(PlatformRoles.Auditors));
            options.AddPolicy("TenantAccess", policy => policy
                .RequireClaim(CurrentTenant.TenantIdClaim));
        });
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<CurrentTenant>();
        builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
        builder.Services.AddScoped<IDbContextFactory<ApplicationDbContext>, TenantDbContextFactory>();
        builder.Services.AddScoped<CircuitHandler, TenantCircuitHandler>();
        builder.Services.AddScoped<UiConnectionState>();
        builder.Services.AddScoped<CircuitHandler>(sp => sp.GetRequiredService<UiConnectionState>());
        builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, TenantUserClaimsPrincipalFactory>();
        builder.Services.AddScoped<TenantSessionValidator>();
        builder.Services.AddScoped<ImpersonationSessionStore>();
        builder.Services.AddScoped<PlatformTenantManagement>();
        builder.Services.AddAuthentication().AddCookie(ImpersonationIdentity.ReturnScheme,options=>
        {
            options.Cookie.Name=".HawalaExchange.ImpersonationReturn";
            options.Cookie.HttpOnly=true;
            options.Cookie.SameSite=SameSiteMode.Strict;
            options.Cookie.SecurePolicy=CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan=TimeSpan.FromMinutes(30);
            options.SlidingExpiration=false;
        });
        builder.Services.AddScoped<ISecurityStampValidator, TenantCookieSecurityStampValidator>();

        // ============================================================
        // 5. Identity Services for Blazor
        // ============================================================
        builder.Services.AddScoped<IdentityRedirectManager>();
        builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

        // ============================================================
        // 6. AutoMapper
        // ============================================================
        builder.Services.AddAutoMapper(cfg =>
        {
            cfg.AddProfile<MappingProfile>();
        }, typeof(MappingProfile).Assembly);

        // ============================================================
        // 7. Register Business Services
        // ============================================================
        builder.Services.AddSingleton<UserPermissionChangeBus>();
        builder.Services.AddScoped<UserPermissionService>();
        builder.Services.AddScoped<HawalaExchange.Application.Interfaces.Services.IUserPermissionService>(sp=>sp.GetRequiredService<UserPermissionService>());
        builder.Services.AddScoped<TenantUserAdministrationService>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler,TenantPermissionAuthorizationHandler>();
        builder.Services.AddAuthorization(options=>options.AddPolicy("TenantBusiness",policy=>policy.RequireAuthenticatedUser().AddRequirements(new TenantPermissionRequirement())));
        builder.Services.AddScoped<IBranchService, BranchService>();
        builder.Services.AddScoped<ICustomerService, CustomerService>();
        builder.Services.AddScoped<ICorrespondentService, CorrespondentService>();
        builder.Services.AddScoped<ICorrespondentCommissionService, CorrespondentCommissionService>();
        builder.Services.AddScoped<ICorrespondentSettlementService, CorrespondentSettlementService>();
        builder.Services.AddScoped<ISelectedRecordsService, SelectedRecordsService>();
        builder.Services.AddScoped<IHawalaCommissionReportService, HawalaCommissionReportService>();
        builder.Services.AddScoped<IAgentCommissionReportService, AgentCommissionReportService>();
        builder.Services.AddScoped<ICashExecutedHawalaService, CashExecutedHawalaService>();
        builder.Services.AddScoped<IAccountStatementService>(services => new AccountStatementService(
            new ApplicationDbContext(services.GetRequiredService<DbContextOptions<ApplicationDbContext>>(),
                services.GetRequiredService<HawalaExchange.Application.Interfaces.ICurrentTenant>()), ownsContext: true));
        builder.Services.AddScoped<IAedDealService, AedDealService>();
        builder.Services.AddScoped<ICurrencyService, CurrencyService>();
        builder.Services.AddScoped<IAccountService, AccountService>();
        builder.Services.AddScoped<IExchangeRateService, ExchangeRateService>();
        builder.Services.AddScoped<ITransactionService, TransactionService>();
        builder.Services.AddScoped<ILedgerService, LedgerService>();
        builder.Services.AddScoped<ITransferService, TransferService>();
        builder.Services.AddScoped<IExpenseService, ExpenseService>();
        builder.Services.AddScoped<IDocumentService, DocumentService>();
        builder.Services.AddScoped<IAuditLogService, AuditLogService>();
        builder.Services.AddScoped<IBalanceService, BalanceService>();
        builder.Services.AddScoped<IReportService, ReportService>();
        builder.Services.AddScoped<IFinancialReportService, FinancialReportService>();
        builder.Services.AddScoped<IAccountBadehkarLimitService, AccountBadehkarLimitService>();
        builder.Services.AddScoped<ICashBalanceAlertService, CashBalanceAlertService>();
        builder.Services.AddScoped<IHawalaService, HawalaService>();
        builder.Services.AddScoped<HawalaImportService>();
        builder.Services.AddScoped<IHawalaImportService>(sp=>sp.GetRequiredService<HawalaImportService>());
        builder.Services.AddScoped<IHawalaImportJobExecutor>(sp=>sp.GetRequiredService<HawalaImportService>());
        builder.Services.AddScoped<HawalaImportQueue>();
        builder.Services.AddScoped<IHawalaImportQueue>(sp => sp.GetRequiredService<HawalaImportQueue>());
        if (builder.Configuration.GetValue("BackgroundWorkers:Enabled", true))
            builder.Services.AddHostedService<HawalaImportWorker>();
        builder.Services.AddScoped<ICapitalInvestmentService, CapitalInvestmentService>();
        builder.Services.AddScoped<IPaymentLocationService, PaymentLocationService>();
        builder.Services.AddScoped<IPaymentLocationAssignmentService, PaymentLocationAssignmentService>();
builder.Services.AddScoped<ICorrespondentDailyRateService, CorrespondentDailyRateService>();
        builder.Services.AddScoped<IFileService, FileService>();

        builder.Services.AddScoped<IAccountMoneyOperationService, AccountMoneyOperationService>();
        builder.Services.AddScoped<IMoneyExchangeOperationService, MoneyExchangeOperationService>();
        builder.Services.AddScoped<ICurrencyCostService, CurrencyCostService>();
        builder.Services.AddScoped<IJournalService, JournalService>();
        builder.Services.AddScoped<ICompanySettingService, CompanySettingService>();
        builder.Services.AddScoped<HawalaExchange.Web.Services.AppDateDisplay>();
        builder.Services.AddScoped<UiReferenceDataCache>();
        builder.Services.AddScoped<IFinancialReceiptPreview, FinancialReceiptPreview>();
        builder.Services.AddScoped<ITenantAdministrationService, TenantAdministrationService>();
        builder.Services.AddScoped<ISaasAdministrationService, SaasAdministrationService>();
        builder.Services.AddScoped<HawalaExchange.Web.Services.PlatformActivityService>();
        builder.Services.AddScoped<ISaasBillingService, SaasBillingService>();
        builder.Services.AddScoped<ISubscriptionAccessService, SubscriptionAccessService>();
        builder.Services.AddScoped<IPlatformUserService, PlatformUserService>();
        builder.Services.AddScoped<ISaasAutomationService, SaasAutomationService>();
        builder.Services.AddScoped<ISaasReportingService, SaasReportingService>();
        builder.Services.AddScoped<IPlatformAuditService, PlatformAuditService>();
        builder.Services.AddSingleton<IPlatformMessageSender, SmtpPlatformMessageSender>();
        if (builder.Configuration.GetValue("BackgroundWorkers:Enabled", true))
            builder.Services.AddHostedService<SaasAutomationWorker>();

        // Export services (customer activities Excel/PDF)
        builder.Services.AddScoped<IExportService, ExportService>();
        builder.Services.AddScoped<IHawalaPaymentHistoryExportService, HawalaPaymentHistoryExportService>();
        builder.Services.AddScoped<ICorrespondentSettlementHistoryExportService, CorrespondentSettlementHistoryExportService>();
        builder.Services.AddSingleton(typeof(WkHtmlToPdfDotNet.Contracts.IConverter),
            new WkHtmlToPdfDotNet.SynchronizedConverter(new WkHtmlToPdfDotNet.PdfTools()));

        // ============================================================
        // 8. Email Sender
        // ============================================================
        builder.Services.Configure<SmtpEmailOptions>(
            builder.Configuration.GetSection(SmtpEmailOptions.SectionName));
        builder.Services.AddSingleton<IEmailSender<ApplicationUser>, SmtpIdentityEmailSender>();

        builder.Services.ProtectTenantServices();
        var app = builder.Build();
        app.UseForwardedHeaders();

        // ============================================================
        // 9. Configure HTTP Request Pipeline
        // ============================================================
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
            app.UseHsts();
        }

        // Must wrap authentication as session validation opens a cancellable SQL connection.
        app.UseMiddleware<AbortedRequestMiddleware>();
        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseRequestLocalization();
        app.UseHttpsRedirection();
        // ✅ Authentication & Authorization Middleware
        app.UseAuthentication();
        app.UseMiddleware<PlatformHomeRedirectMiddleware>();
        // Uploads must never bypass tenant ownership through static-file handling.
        app.UseMiddleware<ProtectedUploadsMiddleware>();
        app.UseStaticFiles();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        // ✅ Map Identity Endpoints
        app.MapAdditionalIdentityEndpoints();
        app.MapControllers();

        app.MapGet("/api/platform/reports/excel", async (
            ISaasReportingService reportingService,
            DateTime? fromDate,
            DateTime? toDate,
            long? planId,
            SubscriptionStatus? status,
            string? currencyCode,
            string? search,
            string? sortBy,
            bool sortDescending,
            CancellationToken cancellationToken) =>
        {
            var file = await reportingService.ExportExcelAsync(new SaasReportFilterDto
            {
                FromDate = fromDate, ToDate = toDate, PlanId = planId, Status = status,
                CurrencyCode = currencyCode, Search = search, SortBy = sortBy ?? "name", SortDescending = sortDescending
            }, cancellationToken);
            return Results.File(file.Content, file.ContentType, file.FileName);
        }).RequireAuthorization("PlatformAccess");

        // Apply every pending migration and seed required data before serving requests.
        await app.InitializeDatabaseAsync();
        await app.RunAsync();
    }
}
