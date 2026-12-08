using System.Security.Claims;

namespace Maintenance.Security;

/// <summary>
/// Operations protected by the Maintenance authorization rules.
/// </summary>
public enum MaintenancePermission
{
    /// <summary>Create a new intervention (MNT-01).</summary>
    CreateIntervention,
    /// <summary>View and filter every intervention (MNT-02).</summary>
    ViewAllInterventions,
    /// <summary>Change an intervention's priority (MNT-03).</summary>
    UpdatePriority,
    /// <summary>Plan and coordinate work: schedule, assign, link properties, notices,
    /// security requests, budget estimates and exchange retries.</summary>
    ManageInterventions,
    /// <summary>Review input from E-services: incident reports and weather alerts (ESV-01..05).</summary>
    ReviewExternalReports,
    /// <summary>Update the operational status of work in progress (MNT-07).</summary>
    UpdateStatus,
    /// <summary>Close an intervention with its completion report (MNT-08).</summary>
    CloseIntervention,
    /// <summary>See the interventions assigned to a technician (MNT-06).</summary>
    ViewAssignments,
    /// <summary>Read reference and operations data (properties, staff, routes, audit, exchanges).</summary>
    ViewOperations
}

/// <summary>
/// Proposed role names to agree with the Registration team.
/// </summary>
public static class MaintenanceRoles
{
    public const string Agent = "Maintenance.Agent";
    public const string Manager = "Maintenance.Manager";
    public const string Technician = "Maintenance.Technician";
}

/// <summary>
/// Proposed service-access claim contract.
/// </summary>
public static class MaintenanceClaims
{
    public const string ServiceAccess = "service_access";
    public const string ServiceName = "Maintenance";
}

/// <summary>
/// Evaluates permissions for the Sprint 1 Maintenance operations.
/// Related requirement: TEC-01.
/// </summary>
/// <remarks>
/// The caller must supply a principal from trusted authentication.
/// This class does not authenticate users or validate tokens.
/// Claim names and role names must be agreed with Registration.
/// </remarks>
public sealed class MaintenanceAuthorization
{
    /// <summary>
    /// Determines whether a user can perform an operation.
    /// </summary>
    /// <param name="user">
    /// The principal supplied by the trusted authentication system.
    /// </param>
    /// <param name="permission">The requested operation.</param>
    /// <returns>
    /// True when an authenticated identity has service access and
    /// a role permitting the operation; otherwise, false.
    /// </returns>
    public bool Can(
        ClaimsPrincipal? user,
        MaintenancePermission permission)
    {
        if (user is null)
        {
            return false;
        }

        // Evaluate each identity independently to avoid combining
        // access from one identity with roles from another.
        return user.Identities.Any(identity =>
            identity.IsAuthenticated
            && identity.HasClaim(
                claim => claim.Type == ClaimTypes.NameIdentifier
                    && !string.IsNullOrWhiteSpace(claim.Value))
            && identity.HasClaim(
                MaintenanceClaims.ServiceAccess,
                MaintenanceClaims.ServiceName)
            && IsAllowed(identity, permission));
    }

    private static bool IsAllowed(
        ClaimsIdentity identity,
        MaintenancePermission permission)
    {
        bool isAgent = identity.HasClaim(
            identity.RoleClaimType,
            MaintenanceRoles.Agent);

        bool isManager = identity.HasClaim(
            identity.RoleClaimType,
            MaintenanceRoles.Manager);

        bool isTechnician = identity.HasClaim(
            identity.RoleClaimType,
            MaintenanceRoles.Technician);

        return permission switch
        {
            MaintenancePermission.CreateIntervention =>
                isAgent || isManager,

            MaintenancePermission.ViewAllInterventions =>
                isAgent || isManager,

            MaintenancePermission.UpdatePriority =>
                isManager,

            MaintenancePermission.ManageInterventions =>
                isAgent || isManager,

            MaintenancePermission.ReviewExternalReports =>
                isAgent || isManager,

            MaintenancePermission.UpdateStatus =>
                isAgent || isManager || isTechnician,

            MaintenancePermission.CloseIntervention =>
                isManager || isTechnician,

            MaintenancePermission.ViewAssignments =>
                isAgent || isManager || isTechnician,

            MaintenancePermission.ViewOperations =>
                isAgent || isManager || isTechnician,

            _ => false
        };
    }
}
