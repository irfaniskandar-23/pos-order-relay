<#
.SYNOPSIS
    Sets up what Bicep can't create for itself (ADR-0025 §6).

.DESCRIPTION
    Run from the owner's laptop, signed in with `az login` and `gh auth login`. PowerShell 7.3 or later.
    It's safe to run again, for example after a rebuild, a new subscription or a renamed repository:
    each step leaves alone what already exists.

    1. Registers the resource providers that main.bicep uses. The deployer can't: it sees only the resource group.
    2. Creates the resource group.
    3. Creates the resource group's $1 monthly budget alert (ADR-0008), and the action group that e-mails
       main.bicep's metric alerts, such as the free database's free-amount alert.
    4. Creates the two robot identities that GitHub Actions signs in as, with their roles and OIDC trust,
       and the custom role that lets the previewer run what-if.
    5. Creates the SQL admin group, with the deployer and the signed-in owner in it (ADR-0010 §1).
    6. Saves the IDs the workflows sign in with, and the SQL admin group's ID, as GitHub secrets.

    The admin API's Entra setup (ADR-0022 action item 3) is infra/secrets.ps1 -Action AdminApi: it needs the
    portal's identity, which the first deploy creates.
#>
param(
    [string] $ResourceGroup = 'pos-order-relay',
    [string] $Location = 'southeastasia',
    # The GitHub repository of the current folder, so a renamed repository needs no edit here.
    [string] $Repository = (gh repo view --json nameWithOwner --jq .nameWithOwner),
    # Where budget alerts go: the signed-in Azure account, so no address is stored in the repository.
    [string] $AlertEmail = (az account show --query user.name --output tsv)
)

$ErrorActionPreference = 'Stop'
# Also stop when an az or gh command fails, not only on PowerShell's own errors.
$PSNativeCommandUseErrorActionPreference = $true

$account = az account show --output json | ConvertFrom-Json
Write-Host "Subscription: $($account.name) ($($account.id)). Repository: $Repository."

# --- 1. Resource providers ---
# Registering is free, and does nothing if the provider is already registered.
foreach ($provider in 'Microsoft.Web', 'Microsoft.Storage', 'Microsoft.ManagedIdentity', 'Microsoft.KeyVault',
    'Microsoft.Sql', 'Microsoft.Insights', 'Microsoft.ServiceBus') {
    az provider register --namespace $provider --wait --output none
}

# --- 2. Resource group ---
$groupId = az group create --name $ResourceGroup --location $Location --query id --output tsv
Write-Host "Resource group: $ResourceGroup"

# --- 3. Budget alert ---
# It e-mails when this resource group's cost reaches 50% or 100% of $1 in a month, or is forecast to pass $1.
# A budget only warns: it can't stop spending. The free tiers are what keep the cost at $0 (ADR-0008).
$budgetName = 'pos-order-relay-budget'
$budgets = "https://management.azure.com$groupId/providers/Microsoft.Consumption/budgets"
$apiVersion = 'api-version=2024-08-01'
# Filters are done in PowerShell, not az's --query: Windows' az.cmd can mangle brackets in its arguments.
$budgetNames = az rest --method get --url "$budgets`?$apiVersion" --query 'value[].name' --output tsv
if ($budgetNames -notcontains $budgetName) {
    function New-Notification([int] $threshold, [string] $type) {
        @{ enabled = $true; operator = 'GreaterThanOrEqualTo'; threshold = $threshold
           thresholdType = $type; contactEmails = @($AlertEmail) }
    }
    $budget = @{
        properties = @{
            category      = 'Cost'
            amount        = 1
            timeGrain     = 'Monthly'
            # A budget must start on the first day of a month, and not before the current month.
            timePeriod    = @{ startDate = (Get-Date -Format 'yyyy-MM-01') + 'T00:00:00Z' }
            notifications = @{
                actualHalf     = New-Notification 50 'Actual'
                actualFull     = New-Notification 100 'Actual'
                forecastedFull = New-Notification 100 'Forecasted'
            }
        }
    }
    # The body goes through a file: JSON quotes don't survive being passed to az on the command line.
    $bodyFile = New-TemporaryFile
    $budget | ConvertTo-Json -Depth 5 | Set-Content $bodyFile
    az rest --method put --url "$budgets/$budgetName`?$apiVersion" --body "@$bodyFile" --output none
    Remove-Item $bodyFile
    Write-Host "Budget: $budgetName created, alerts to $AlertEmail"
}
else {
    Write-Host "Budget: $budgetName already exists"
}

# The e-mail address for main.bicep's metric alerts lives here, beside the budget's, not in the repository.
$alertGroupName = 'pos-order-relay-alerts'
$alertGroupNames = az monitor action-group list --resource-group $ResourceGroup --query '[].name' --output tsv
if ($alertGroupNames -notcontains $alertGroupName) {
    # The short name, at most 12 characters, is what an alert e-mail shows as its sender.
    az monitor action-group create --name $alertGroupName --resource-group $ResourceGroup --short-name 'pos-relay' `
        --action email owner $AlertEmail --output none
    Write-Host "Action group: $alertGroupName created, alerts to $AlertEmail"
}
else {
    Write-Host "Action group: $alertGroupName already exists"
}

# --- 4. Robot identities for GitHub Actions ---
# On each run GitHub signs a statement of which repository and event the run belongs to (its "subject").
# Each identity trusts one subject, so it signs in only for that kind of run. No password is stored.
# New repositories put their numeric IDs in the subject (repo:owner@123/name@456), so a different
# repository given the same name later isn't trusted.
$subjectPrefix = gh api "repos/$Repository/actions/oidc/customization/sub" --jq .sub_claim_prefix

function New-RobotIdentity([string] $name, [string] $trustedRun) {
    $identity = az identity create --name $name --resource-group $ResourceGroup --location $Location --output json |
        ConvertFrom-Json
    az identity federated-credential create --identity-name $name --resource-group $ResourceGroup `
        --name 'github' --issuer 'https://token.actions.githubusercontent.com' `
        --subject "${subjectPrefix}:$trustedRun" --audiences 'api://AzureADTokenExchange' --output none
    Write-Host "Identity: $name, trusted for $trustedRun"
    $identity
}

function Grant-Role($identity, [string] $role, [string] $condition) {
    $assigned = az role assignment list --scope $groupId --output json | ConvertFrom-Json |
        Where-Object { $_.principalId -eq $identity.principalId -and $_.roleDefinitionName -eq $role }
    if ($assigned) {
        return
    }
    $conditionArguments = if ($condition) { @('--condition', $condition, '--condition-version', '2.0') } else { @() }
    # The object ID and type are given, so Azure doesn't have to look up an identity created seconds ago.
    az role assignment create --assignee-object-id $identity.principalId --assignee-principal-type ServicePrincipal `
        --role $role --scope $groupId @conditionArguments --output none
    Write-Host "Role: $role for $($identity.name)"
}

# The previewer runs the what-if preview on pull requests (ADR-0025 §5). It can read, and preview, nothing else.
# Reader alone isn't enough: what-if needs one more permission (Microsoft Learn, "Required permissions":
# https://learn.microsoft.com/azure/azure-resource-manager/bicep/deploy-what-if#required-permissions).
# A custom role holds just that permission. A preview changes nothing in Azure.
$previewRole = 'Bicep what-if preview (pos-order-relay)'
if (-not (az role definition list --name $previewRole --custom-role-only --output json | ConvertFrom-Json)) {
    $roleFile = New-TemporaryFile
    @{
        Name             = $previewRole
        Description      = 'Previews Bicep changes with what-if. Changes nothing.'
        Actions          = @('Microsoft.Resources/deployments/whatIf/action')
        AssignableScopes = @($groupId)
    } | ConvertTo-Json | Set-Content $roleFile
    az role definition create --role-definition "@$roleFile" --output none
    Remove-Item $roleFile
    Write-Host "Custom role: $previewRole created"
}
$previewer = New-RobotIdentity 'github-previewer' 'pull_request'
Grant-Role $previewer 'Reader'
Grant-Role $previewer $previewRole

# The deployer runs Bicep and the deploys after a merge to main, and only there.
$deployer = New-RobotIdentity 'github-deployer' 'ref:refs/heads/main'
Grant-Role $deployer 'Contributor'
# Bicep grants the apps' managed identities their roles, so the deployer may assign roles too, with two limits,
# from Microsoft's examples (https://learn.microsoft.com/azure/role-based-access-control/delegate-role-assignments-examples):
# never Owner, User Access Administrator or Role Based Access Control Administrator, so it can't hand out the power
# to assign roles; and only to service principals, such as the apps, never to a person.
$adminRoles = '8e3af657-a8ff-443c-a75c-2fe8c4bcb635, 18d7d88d-d35e-4fb5-a5c3-7773c20a72d9, f58310d9-a9f6-439a-9e8d-f62e7b41a168'
$onlyAppsAndNoAdminRoles = @(
    "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR ("
    "@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAllValues:GuidNotEquals {$adminRoles}"
    " AND @Request[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'}))"
    " AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR ("
    "@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAllValues:GuidNotEquals {$adminRoles}"
    " AND @Resource[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'}))"
) -join ''
Grant-Role $deployer 'Role Based Access Control Administrator' $onlyAppsAndNoAdminRoles

# --- 5. SQL admin group ---
# The SQL server's Entra admin is this group, so both the deployer (migrations, the apps' users) and the owner
# (one-off SQL, such as demo data) can sign in. Bicep names the group by its ID; it can't create Entra groups.
$sqlAdminGroupName = 'pos-order-relay-sql-admins'
$sqlAdminGroupId = az ad group list --display-name $sqlAdminGroupName --query '[0].id' --output tsv
if (-not $sqlAdminGroupId) {
    $sqlAdminGroupId = az ad group create --display-name $sqlAdminGroupName --mail-nickname $sqlAdminGroupName `
        --query id --output tsv
    Write-Host "Group: $sqlAdminGroupName created"
}
$ownerId = az ad signed-in-user show --query id --output tsv
foreach ($memberId in $deployer.principalId, $ownerId) {
    if ((az ad group member check --group $sqlAdminGroupId --member-id $memberId --query value --output tsv) -ne 'true') {
        az ad group member add --group $sqlAdminGroupId --member-id $memberId --output none
    }
}
Write-Host "Group: $sqlAdminGroupName holds the deployer and the owner"

# --- 6. GitHub secrets ---
# These are IDs, not passwords: the OIDC trust above is what protects the sign-in. They're kept as secrets,
# as Microsoft's steps advise, so GitHub hides them in this public repository's logs.
gh secret set AZURE_TENANT_ID --repo $Repository --body $account.tenantId
gh secret set AZURE_SUBSCRIPTION_ID --repo $Repository --body $account.id
gh secret set AZURE_PREVIEWER_CLIENT_ID --repo $Repository --body $previewer.clientId
gh secret set AZURE_DEPLOYER_CLIENT_ID --repo $Repository --body $deployer.clientId
gh secret set AZURE_SQL_ADMIN_GROUP_ID --repo $Repository --body $sqlAdminGroupId
Write-Host 'GitHub secrets: saved. Done.'
