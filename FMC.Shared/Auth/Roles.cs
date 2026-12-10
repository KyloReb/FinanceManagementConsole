namespace FMC.Shared.Auth;

/// <summary>
/// Constants defining the primary authorization roles in the FMC system.
/// </summary>
public static class Roles
{
    /// <summary>
    /// System Administrator and Developer role. Complete access to user management and configuration.
    /// </summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>
    /// Highest business privilege level. Access to all financial records, audit logs, and system governance.
    /// </summary>
    public const string CEO = "CEO";

    /// <summary>
    /// Financial operations role. Authorized to initiate credit/debit requests for cardholders.
    /// </summary>
    public const string Maker = "Maker";

    /// <summary>
    /// Financial verification role. Authorized to approve or reject pending transaction requests.
    /// </summary>
    public const string Approver = "Approver";

    /// <summary>
    /// Standard privilege level. Access to personal financial data only.
    /// </summary>
    public const string User = "User";

    /// <summary>
    /// Cross-organizational approval authority. Authorized to approve or reject
    /// pending transaction requests initiated by SuperAdmin accounts.
    /// </summary>
    public const string SuperAdminApprover = "SuperAdminApprover";

    /// <summary>
    /// Roles permitted to open the Audit Trail. Shared by the page's role gate and the
    /// navigation link so visibility and access cannot drift. Data remains tenant-scoped
    /// server-side for everyone except SuperAdmin/SuperAdminApprover.
    /// </summary>
    public const string AuditTrail = SuperAdmin + "," + SuperAdminApprover + "," + CEO + "," + Maker + "," + Approver;
}
