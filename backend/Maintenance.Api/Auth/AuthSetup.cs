using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;

namespace Maintenance.Api.Auth;

/// <summary>Registers sign-in and the TEC-01 permission policies.</summary>
public static class AuthSetup
{
    /// <summary>Policy every Maintenance user passes: signed in with service_access = Maintenance.</summary>
    public const string MaintenanceUserPolicy = "MaintenanceUser";

    /// <summary>Adds token authentication, the user store and one policy per <see cref="MaintenancePermission"/>.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">App configuration (reads the "Auth" section).</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMaintenanceAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();

        services.AddSingleton(options);
        services.AddSingleton(new TokenService(options));
        services.AddSingleton(new UserStore(options.Users));
        services.AddSingleton<MaintenanceAuthorization>();

        services.AddAuthentication(TokenAuthenticationHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, TokenAuthenticationHandler>(
                TokenAuthenticationHandler.SchemeName, null);

        var rules = new MaintenanceAuthorization();
        services.AddAuthorization(auth =>
        {
            auth.AddPolicy(MaintenanceUserPolicy, p => p
                .RequireAuthenticatedUser()
                .RequireClaim(MaintenanceClaims.ServiceAccess, MaintenanceClaims.ServiceName));

            foreach (var permission in Enum.GetValues<MaintenancePermission>())
            {
                auth.AddPolicy(permission.ToString(), p => p
                    .RequireAuthenticatedUser()
                    .RequireAssertion(ctx => rules.Can(ctx.User, permission)));
            }
        });

        return services;
    }
}
