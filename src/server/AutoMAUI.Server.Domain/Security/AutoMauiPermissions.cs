namespace AutoMAUI.Server.Domain.Security;

/// <summary>
/// Defines all granular RBAC permission constants and the canonical role-to-permission matrix.
/// Every permission has a matching ASP.NET Core authorization policy registered automatically.
/// </summary>
public static class AutoMauiPermissions
{
    /// <summary>
    /// Claim type carrying granular permission identifiers on role claims, JWT access tokens, and API Key principals.
    /// </summary>
    public const string ClaimType = "permission";

    // Identity
    /// <summary>Read user accounts.</summary>
    public const string IdentityUsersRead = "identity.users.read";
    /// <summary>Create user accounts.</summary>
    public const string IdentityUsersCreate = "identity.users.create";
    /// <summary>Update user accounts.</summary>
    public const string IdentityUsersUpdate = "identity.users.update";
    /// <summary>Disable user accounts.</summary>
    public const string IdentityUsersDisable = "identity.users.disable";
    /// <summary>Read roles and permission mappings.</summary>
    public const string IdentityRolesRead = "identity.roles.read";
    /// <summary>Assign or modify non-Root user roles.</summary>
    public const string IdentityRolesManage = "identity.roles.manage";

    // Provider accounts
    /// <summary>Read provider account profiles.</summary>
    public const string ProvidersAccountsRead = "providers.accounts.read";
    /// <summary>Create provider account profiles.</summary>
    public const string ProvidersAccountsCreate = "providers.accounts.create";
    /// <summary>Update provider account profiles.</summary>
    public const string ProvidersAccountsUpdate = "providers.accounts.update";
    /// <summary>Delete provider account profiles.</summary>
    public const string ProvidersAccountsDelete = "providers.accounts.delete";
    /// <summary>Validate provider account credentials.</summary>
    public const string ProvidersAccountsValidate = "providers.accounts.validate";
    /// <summary>Set default provider account profile per provider.</summary>
    public const string ProvidersAccountsSetDefault = "providers.accounts.set-default";

    // Provisioning
    /// <summary>Read provisioned inference instances and endpoints.</summary>
    public const string ProvisioningInstancesRead = "provisioning.instances.read";
    /// <summary>Provision new inference instances.</summary>
    public const string ProvisioningInstancesCreate = "provisioning.instances.create";
    /// <summary>Refresh endpoint and status metadata.</summary>
    public const string ProvisioningInstancesRefresh = "provisioning.instances.refresh";
    /// <summary>Terminate provisioned inference instances.</summary>
    public const string ProvisioningInstancesTerminate = "provisioning.instances.terminate";
    /// <summary>Select an explicit provider account profile during provisioning.</summary>
    public const string ProvisioningAccountsSelect = "provisioning.accounts.select";

    // Models
    /// <summary>Read configured GGUF models and availability.</summary>
    public const string ModelsRead = "models.read";
    /// <summary>Configure GGUF model settings.</summary>
    public const string ModelsConfigure = "models.configure";
    /// <summary>Initiate GGUF model downloads.</summary>
    public const string ModelsDownload = "models.download";
    /// <summary>Delete cached GGUF models.</summary>
    public const string ModelsDelete = "models.delete";

    // Inference
    /// <summary>Read inference status and capabilities.</summary>
    public const string InferenceRead = "inference.read";
    /// <summary>Invoke inference warm-up or structured generation.</summary>
    public const string InferenceChat = "inference.chat";
    /// <summary>Configure inference backend settings.</summary>
    public const string InferenceConfigure = "inference.configure";

    // Workflows
    /// <summary>Read workflows, revisions, executions, authoring catalog, and custom manifests.</summary>
    public const string WorkflowsRead = "workflows.read";
    /// <summary>Create workflows, proposals, and register custom manifests.</summary>
    public const string WorkflowsCreate = "workflows.create";
    /// <summary>Update workflows and custom manifests.</summary>
    public const string WorkflowsUpdate = "workflows.update";
    /// <summary>Start and cancel workflow executions.</summary>
    public const string WorkflowsExecute = "workflows.execute";
    /// <summary>Explicitly approve workflow proposals.</summary>
    public const string WorkflowsApprove = "workflows.approve";

    // Configuration and diagnostics
    /// <summary>Read server, tunnel, and setup configuration status.</summary>
    public const string ConfigurationRead = "configuration.read";
    /// <summary>Update non-secret server and tunnel configuration.</summary>
    public const string ConfigurationUpdate = "configuration.update";
    /// <summary>Manage secret references and API keys.</summary>
    public const string ConfigurationSecretsManage = "configuration.secrets.manage";
    /// <summary>Read full diagnostic health checks.</summary>
    public const string HealthRead = "health.read";
    /// <summary>Read security and operational audit records.</summary>
    public const string AuditRead = "audit.read";

    /// <summary>
    /// Complete registry of all granular permissions. The <see cref="AutoMauiRoles.Root"/> role is guaranteed to hold every permission in this list.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
    [
        IdentityUsersRead,
        IdentityUsersCreate,
        IdentityUsersUpdate,
        IdentityUsersDisable,
        IdentityRolesRead,
        IdentityRolesManage,

        ProvidersAccountsRead,
        ProvidersAccountsCreate,
        ProvidersAccountsUpdate,
        ProvidersAccountsDelete,
        ProvidersAccountsValidate,
        ProvidersAccountsSetDefault,

        ProvisioningInstancesRead,
        ProvisioningInstancesCreate,
        ProvisioningInstancesRefresh,
        ProvisioningInstancesTerminate,
        ProvisioningAccountsSelect,

        ModelsRead,
        ModelsConfigure,
        ModelsDownload,
        ModelsDelete,

        InferenceRead,
        InferenceChat,
        InferenceConfigure,

        WorkflowsRead,
        WorkflowsCreate,
        WorkflowsUpdate,
        WorkflowsExecute,
        WorkflowsApprove,

        ConfigurationRead,
        ConfigurationUpdate,
        ConfigurationSecretsManage,
        HealthRead,
        AuditRead
    ];

    /// <summary>
    /// Returns the canonical permission set assigned to a given role during idempotent startup seeding.
    /// </summary>
    /// <param name="roleName">The canonical role name from <see cref="AutoMauiRoles"/>.</param>
    /// <returns>The read-only list of permissions granted to the role.</returns>
    public static IReadOnlyList<string> GetDefaultPermissionsForRole(string roleName)
    {
        return roleName switch
        {
            AutoMauiRoles.Root => All,

            AutoMauiRoles.Administrator => All
                .Where(static p => p != ConfigurationSecretsManage)
                .ToArray(),

            AutoMauiRoles.InfrastructureManager =>
            [
                ProvidersAccountsRead,
                ProvidersAccountsValidate,
                ProvisioningInstancesRead,
                ProvisioningInstancesCreate,
                ProvisioningInstancesRefresh,
                ProvisioningInstancesTerminate,
                ProvisioningAccountsSelect,
                InferenceRead,
                InferenceConfigure,
                ConfigurationRead,
                ConfigurationUpdate,
                HealthRead,
                AuditRead
            ],

            AutoMauiRoles.ProviderManager =>
            [
                ProvidersAccountsRead,
                ProvidersAccountsCreate,
                ProvidersAccountsUpdate,
                ProvidersAccountsDelete,
                ProvidersAccountsValidate,
                ProvidersAccountsSetDefault,
                ProvisioningInstancesRead,
                ProvisioningAccountsSelect,
                HealthRead
            ],

            AutoMauiRoles.ModelManager =>
            [
                ModelsRead,
                ModelsConfigure,
                ModelsDownload,
                ModelsDelete,
                InferenceRead,
                InferenceChat,
                InferenceConfigure,
                HealthRead
            ],

            AutoMauiRoles.WorkflowManager =>
            [
                WorkflowsRead,
                WorkflowsCreate,
                WorkflowsUpdate,
                WorkflowsExecute,
                WorkflowsApprove,
                InferenceRead,
                InferenceChat,
                HealthRead
            ],

            AutoMauiRoles.Operator =>
            [
                ProvidersAccountsRead,
                ProvisioningInstancesRead,
                ProvisioningInstancesRefresh,
                ProvisioningAccountsSelect,
                ModelsRead,
                InferenceRead,
                InferenceChat,
                WorkflowsRead,
                WorkflowsExecute,
                HealthRead
            ],

            AutoMauiRoles.Viewer =>
            [
                ProvidersAccountsRead,
                ProvisioningInstancesRead,
                ModelsRead,
                InferenceRead,
                WorkflowsRead,
                ConfigurationRead,
                HealthRead
            ],

            _ => []
        };
    }
}
