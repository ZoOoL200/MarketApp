using System.Security.Claims;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Infrastructure.Identity;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Infrastructure.Repositories;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace MarketApp.Infrastructure.Extension;

public static class ServiceCollectionsExtension
{
    public static IServiceCollection AddMarketInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("MarketDatabase")
            ?? throw new InvalidOperationException(
                "Connection string 'MarketDatabase' was not found.");

        services.AddHttpContextAccessor();
        services.AddHostedService<MarketApp.Infrastructure.Monitoring.NotificationDispatcher>();
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddDataProtection();

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            // E-mail is optional (no e-mail recovery); duplicates are still rejected when one is given.
            options.User.RequireUniqueEmail = false;

            options.Password.RequiredLength = 4;
            options.Password.RequireUppercase = false;
            options.Password.RequireLowercase = false;
            options.Password.RequireDigit = false;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequiredUniqueChars = 0;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan =
                TimeSpan.FromMinutes(15);
        })
        .AddRoles<IdentityRole<Guid>>()
        .AddEntityFrameworkStores<AppDbContext>()
        .AddSignInManager()
        .AddDefaultTokenProviders();

        var jwtSettings = configuration
            .GetRequiredSection("Jwt")
            .Get<JwtSettings>()
            ?? throw new InvalidOperationException(
                "JWT configuration is missing.");

        var signingKey = jwtSettings.CreateSigningKey();

        services.AddSingleton(jwtSettings);
        services.AddSingleton<
            IAccessTokenService,
            JwtAccessTokenService>();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwtSettings.Issuer,

                        ValidateAudience = true,
                        ValidAudience = jwtSettings.Audience,

                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = signingKey,
                        RequireSignedTokens = true,
                        ValidAlgorithms =
                            new[] { SecurityAlgorithms.HmacSha256 },

                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        ClockSkew = TimeSpan.FromSeconds(30),

                        NameClaimType = ClaimTypes.Name,
                        RoleClaimType = ClaimTypes.Role
                    };
            });

        services.AddScoped(
            typeof(IGeneralRepository<>),
            typeof(GeneralRepository<>));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IPortalQueries, PortalQueries>();
        services.AddScoped<IdentityInitializer>();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IAuthSessionService, AuthSessionService>();

        services.AddScoped<IPasswordRecoveryService, PasswordRecoveryService>();
        services.AddScoped<MarketApp.Infrastructure.OpeningImport.OpeningValidator>();

        services.AddScoped<
            IUserManagementService,
            UserManagementService>();

        services.AddScoped<
            IUserRoleService,
            UserRoleService>();

        services.AddScoped<
            IBranchAccessService,
            BranchAccessService>();

        services.AddScoped<
            IStockTransferAccessService,
            StockTransferAccessService>();

        services.AddScoped<ISalesQueries, SalesQueries>();

        services.AddScoped<
            IStakeholderExpenseQueries,
            StakeholderExpenseQueries>();

        services.AddScoped<IAccountingQueries, AccountingQueries>();
        services.AddScoped<ManagerLedgerService>();
        services.AddScoped<WithdrawalService>();
        services.AddScoped<PurchaseSettlementService>();
        services.AddScoped<TransferApprovalService>();
        services.AddScoped<PendingSaleService>(); services.AddScoped<CashierRegisterService>(); services.AddScoped<BranchWatchService>(); services.AddHostedService<BranchWatchWorker>();
        services.AddScoped<GoodsRequestService>();
        services.AddScoped<MarketApp.Application.Interfaces.Services.IManagerLedgerPosting>(sp => sp.GetRequiredService<ManagerLedgerService>());
            services.AddScoped<ExchangeRateService>();
            services.AddScoped<UsdPricingService>();
            services.AddScoped<PurchaseCurrencyService>();
            services.AddScoped<BulkPricingService>();
            services.AddScoped<ProductReportService>();
            services.AddScoped<BusinessReportService>();
            services.AddScoped<SalesActivityReports>();

        services.AddScoped<
            IInventoryOperationsQueries,
            InventoryOperationsQueries>();

        services.AddProductPhotos(configuration);

        return services;
    }
}