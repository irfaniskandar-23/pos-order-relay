<#
.SYNOPSIS
    Writes the order plane and ops portal secrets to Key Vault.

.DESCRIPTION
    Run from the owner's laptop, signed in with `az login`, after the deploy has created the vault.
    PowerShell 7.4 or later. Bicep never holds a secret value: this script is the only writer.

    -Action SigningKey      Creates Tokens--SigningKey, an RSA 2048 private key in PEM, if there is none.
    -Action NewClient       Creates a client: its platform, scope and secret hash. With -ForSimulator, it also
                            keeps the raw secret as Simulator--ClientId and Simulator--ClientSecret (§5);
                            otherwise it shows the secret once, to hand to the client.
    -Action RotateSecret    Gives a client a new secret and keeps the old hash as PreviousSecretHash.
                            Both work until FinishRotation. Wait one configuration reload (30 minutes)
                            before handing the new secret over.
    -Action FinishRotation  Disables the client's PreviousSecretHash, so the old secret stops working.
    -Action PosKey          Creates PosKeys--{PosCustomerId}, a POS customer's key, if there is none (§3). The mock POS
                            accepts it, and the processor will send it. It's never shown.
    -Action SwitchKey       Creates MockPos--SwitchKey, the key to the mock POS's failure switches, if there is none
                            (M2). It's shown once, to whoever runs the demo.
    -Action SignIn          Creates the ops portal's sign-in app registration, for any Microsoft account, and keeps
                            its client secret as OpsPortal--SignInSecret, if there is none (ADR-0023 §1). It shows
                            the client ID, to save as the GitHub variable OPS_PORTAL_SIGN_IN_CLIENT_ID.
    -Action AdminApi        Creates the order plane's admin API registration with the app role Orders.Admin, and
                            gives that role to the ops portal's identity and to you (ADR-0022 §4). It shows the
                            client ID, to save as the GitHub variable ADMIN_API_CLIENT_ID. Writes no secret.
    -Action DailyOrders     Lets the daily orders workflow read the simulator's ID and secret, and no other secret
                            (ADR-0022 §5). Run it once, after -Action NewClient -ForSimulator. Writes no secret.
    -Action GeminiKey       Prompts for the demo Gemini API key and stores it as OpsPortal--GeminiApiKey (ADR-0029).

    Rotating the signing key isn't scripted yet: see docs/open-questions.md.

.EXAMPLE
    ./infra/secrets.ps1 -Action SigningKey
    ./infra/secrets.ps1 -Action NewClient -ClientId ([guid]::NewGuid().ToString('N')) -ForSimulator
    ./infra/secrets.ps1 -Action PosKey -PosCustomerId 1042
    ./infra/secrets.ps1 -Action SwitchKey
    ./infra/secrets.ps1 -Action SignIn
    ./infra/secrets.ps1 -Action AdminApi
    ./infra/secrets.ps1 -Action DailyOrders
    ./infra/secrets.ps1 -Action GeminiKey
#>
#Requires -Version 7.4
param(
    [Parameter(Mandatory)]
    [ValidateSet('SigningKey', 'NewClient', 'RotateSecret', 'FinishRotation', 'PosKey', 'SwitchKey', 'SignIn', 'AdminApi', 'DailyOrders', 'GeminiKey')]
    [string] $Action,

    # Grab allows at most 32 characters. Key Vault names allow only letters, digits and dashes.
    [ValidatePattern('^[A-Za-z0-9-]{1,32}$')]
    [string] $ClientId,

    [switch] $ForSimulator,

    # The POS's customer numbers run from 1000 to 9999 (data model, PosCustomers).
    [ValidateRange(1000, 9999)]
    [int] $PosCustomerId,

    [string] $ResourceGroup = 'pos-order-relay'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$platform = 'grab'
$scope = 'food.partner_api'

if ($Action -eq 'PosKey' -and -not $PosCustomerId) {
    throw '-Action PosKey needs -PosCustomerId.'
}

if ($Action -notin 'SigningKey', 'PosKey', 'SwitchKey', 'SignIn', 'AdminApi', 'DailyOrders', 'GeminiKey' -and -not $ClientId) {
    throw "-Action $Action needs -ClientId."
}

# The vault's name ends with a code Bicep makes unique to the resource group (infra/main.bicep).
$vault = az keyvault list --resource-group $ResourceGroup --query "[?starts_with(name, 'posrelay-')] | [0].name" --output tsv
if (-not $vault) {
    throw "No vault in $ResourceGroup yet. It's created by the deploy, after the Key Vault PR merges."
}
Write-Host "Vault: $vault"

# Writing secrets needs a data role, even for the subscription's owner. The script grants it to whoever runs it.
function Grant-SecretsOfficer {
    $vaultId = az keyvault show --name $vault --query id --output tsv
    $userId = az ad signed-in-user show --query id --output tsv
    $assigned = az role assignment list --assignee $userId --scope $vaultId --role 'Key Vault Secrets Officer' --output json |
        ConvertFrom-Json
    if ($assigned) {
        return
    }

    az role assignment create --assignee-object-id $userId --assignee-principal-type User `
        --role 'Key Vault Secrets Officer' --scope $vaultId --output none
    Write-Host 'Role: Key Vault Secrets Officer granted to you. Waiting for Azure to apply it...'

    # A new role takes a minute or two to apply (Microsoft Learn, "Assign a Key Vault RBAC role").
    # A refusal is expected meanwhile, so a failed az call mustn't stop the script here.
    $PSNativeCommandUseErrorActionPreference = $false
    for ($attempt = 1; $attempt -le 12; $attempt++) {
        az keyvault secret list --vault-name $vault --maxresults 1 --output none 2>$null
        if ($LASTEXITCODE -eq 0) {
            return
        }
        Start-Sleep -Seconds 10
    }
    throw 'The role still isn''t applied after 2 minutes. Run the script again shortly.'
}

# The value goes through a file, so it never appears in the process list or the shell's history.
function Set-Secret([string] $name, [string] $value) {
    $file = New-TemporaryFile
    try {
        Set-Content -Path $file -Value $value -NoNewline
        az keyvault secret set --vault-name $vault --name $name --file $file --output none
    }
    finally {
        Remove-Item $file
    }
}

# A missing or disabled secret comes back as $null. The az call fails for those, which is expected here.
function Get-Secret([string] $name) {
    $PSNativeCommandUseErrorActionPreference = $false
    $value = az keyvault secret show --vault-name $vault --name $name --query value --output tsv 2>$null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    return $value
}

# 32 random letters and digits: Grab's maximum, and too random to guess, so a fast hash is enough (ADR-0022 §1).
function New-ClientSecret {
    $characters = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
    $secret = [System.Text.StringBuilder]::new()
    for ($i = 0; $i -lt 32; $i++) {
        $index = [System.Security.Cryptography.RandomNumberGenerator]::GetInt32($characters.Length)
        [void] $secret.Append($characters[$index])
    }
    return $secret.ToString()
}

function Get-SecretHash([string] $secret) {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($secret)
    $hash = [System.Security.Cryptography.SHA256]::HashData($bytes)
    return [System.Convert]::ToHexString($hash).ToLowerInvariant()
}

function Publish-NewSecret([string] $secret) {
    if ($ForSimulator) {
        Set-Secret 'Simulator--ClientId' $ClientId
        Set-Secret 'Simulator--ClientSecret' $secret
        Write-Host 'The simulator reads its secret from the vault with your az login.'
    }
    else {
        Write-Host "Client secret, shown once. Give it to the client now: $secret"
    }
}

# Graph takes a JSON body through a file, as -Action SignIn does, so PowerShell's quoting can't break it.
function Invoke-Graph([string] $method, [string] $url, $body) {
    if ($null -eq $body) {
        return az rest --method $method --url $url --output json | ConvertFrom-Json
    }
    $file = New-TemporaryFile
    try {
        Set-Content -Path $file -Value ($body | ConvertTo-Json -Depth 10 -Compress) -NoNewline
        return az rest --method $method --url $url --body "@$file" --headers 'Content-Type=application/json' --output json |
            ConvertFrom-Json
    }
    finally {
        Remove-Item $file
    }
}

# Gives the API's app role to one principal, unless it has it already.
# https://learn.microsoft.com/graph/api/serviceprincipal-post-approleassignedto
function Grant-AppRole([string] $apiSpId, [string] $roleId, [string] $principalId, [string] $who) {
    $assigned = Invoke-Graph GET "https://graph.microsoft.com/v1.0/servicePrincipals/$apiSpId/appRoleAssignedTo" $null
    $existing = $assigned.value | Where-Object { $_.principalId -eq $principalId -and $_.appRoleId -eq $roleId }
    if ($existing) {
        Write-Host "Orders.Admin: $who has it already."
        return
    }
    $assignment = @{ principalId = $principalId; resourceId = $apiSpId; appRoleId = $roleId }
    Invoke-Graph POST "https://graph.microsoft.com/v1.0/servicePrincipals/$apiSpId/appRoleAssignedTo" $assignment | Out-Null
    Write-Host "Orders.Admin: given to $who."
}

if ($Action -ne 'AdminApi') {
    Grant-SecretsOfficer
}
$clientPrefix = "OAuthClients--$ClientId"

switch ($Action) {
    'DailyOrders' {
        $vaultId = az keyvault show --name $vault --query id --output tsv
        $deployerId = az identity show --resource-group $ResourceGroup --name github-deployer --query principalId --output tsv
        foreach ($name in 'Simulator--ClientId', 'Simulator--ClientSecret') {
            if (-not (Get-Secret $name)) {
                throw "$name doesn't exist. Use -Action NewClient with -ForSimulator first."
            }
            # One secret as the scope, so the workflow can't read the signing key or the POS keys.
            # https://learn.microsoft.com/azure/key-vault/general/rbac-guide#using-azure-rbac-secret-key-and-certificate-permissions-with-key-vault
            az role assignment create --assignee-object-id $deployerId --assignee-principal-type ServicePrincipal `
                --role 'Key Vault Secrets User' --scope "$vaultId/secrets/$name" --output none
            Write-Host "The daily orders workflow can read $name."
        }
    }

    'GeminiKey' {
        $name = 'OpsPortal--GeminiApiKey'
        $existingName = az keyvault secret list --vault-name $vault --query "[?name=='$name'] | [0].name" --output tsv
        if ($existingName) {
            Write-Host "$name already exists."
            break
        }

        $apiKey = (Read-Host 'Gemini API key for the synthetic demo' -MaskInput).Trim()
        if (-not $apiKey) {
            throw 'Enter the Gemini API key from AI Studio.'
        }

        Set-Secret $name $apiKey
        Write-Host "$name created."
    }

    'SigningKey' {
        if (Get-Secret 'Tokens--SigningKey') {
            Write-Host 'Tokens--SigningKey already exists. Left as it is.'
            break
        }
        $rsa = [System.Security.Cryptography.RSA]::Create(2048)
        try {
            Set-Secret 'Tokens--SigningKey' $rsa.ExportPkcs8PrivateKeyPem()
        }
        finally {
            $rsa.Dispose()
        }
        Write-Host 'Tokens--SigningKey created. Restart the order plane to load it: az functionapp restart.'
    }

    'NewClient' {
        if (Get-Secret "$clientPrefix--SecretHash") {
            throw "Client $ClientId already exists. Use -Action RotateSecret to give it a new secret."
        }
        $secret = New-ClientSecret
        Set-Secret "$clientPrefix--Platform" $platform
        Set-Secret "$clientPrefix--AllowedScopes" $scope
        Set-Secret "$clientPrefix--SecretHash" (Get-SecretHash $secret)
        Write-Host "Client $ClientId created."
        Publish-NewSecret $secret
    }

    'RotateSecret' {
        $currentHash = Get-Secret "$clientPrefix--SecretHash"
        if (-not $currentHash) {
            throw "Client $ClientId doesn't exist. Use -Action NewClient."
        }
        $secret = New-ClientSecret
        Set-Secret "$clientPrefix--PreviousSecretHash" $currentHash
        Set-Secret "$clientPrefix--SecretHash" (Get-SecretHash $secret)
        Write-Host "Client $ClientId has a new secret. The old one works until -Action FinishRotation."
        Write-Host 'Wait 30 minutes, one configuration reload, before the client switches.'
        Publish-NewSecret $secret
    }

    'FinishRotation' {
        if (-not (Get-Secret "$clientPrefix--PreviousSecretHash")) {
            Write-Host "Client $ClientId has no rotation under way."
            break
        }
        # Disabled, not deleted: the configuration provider never loads a disabled secret, and the next
        # rotation simply writes a new, enabled version (Microsoft Learn, "Disabled and expired secrets").
        az keyvault secret set-attributes --vault-name $vault --name "$clientPrefix--PreviousSecretHash" `
            --enabled false --output none
        Write-Host "Client $ClientId's old secret stops working at the next configuration reload."
    }

    'PosKey' {
        $name = "PosKeys--$PosCustomerId"
        if (Get-Secret $name) {
            Write-Host "$name already exists. Left as it is."
            break
        }
        Set-Secret $name (New-ClientSecret)
        Write-Host "$name created. Restart the mock POS so App Service reads it again: az webapp restart."
    }

    'SwitchKey' {
        $name = 'MockPos--SwitchKey'
        if (Get-Secret $name) {
            Write-Host "$name already exists. Left as it is."
            break
        }
        $switchKey = New-ClientSecret
        Set-Secret $name $switchKey
        Write-Host "$name created. Send it in the X-Switch-Key header; it isn't shown again:"
        Write-Host $switchKey
        Write-Host 'Restart the mock POS so App Service reads it: az webapp restart.'
    }

    'SignIn' {
        $name = 'OpsPortal--SignInSecret'
        $displayName = 'ops-portal-sign-in'
        $portalHost = az webapp list --resource-group $ResourceGroup `
            --query "[?starts_with(name, 'ops-portal-')] | [0].defaultHostName" --output tsv
        $appId = az ad app list --display-name $displayName --query '[0].appId' --output tsv
        if (-not $appId) {
            $appId = az ad app create --display-name $displayName --sign-in-audience AzureADMyOrg `
                --web-redirect-uris "https://$portalHost/.auth/login/aad/callback" --enable-id-token-issuance true `
                --query appId --output tsv
            Write-Host "App registration $displayName created."
        }

        # Personal accounts need version 2 access tokens, set in the same Graph call. A new app has no api
        # section, so az ad app update --set can't reach it. Run every time, so a rerun finishes the job.
        $objectId = az ad app show --id $appId --query id --output tsv
        $audienceFile = New-TemporaryFile
        try {
            Set-Content -Path $audienceFile -Value '{"api":{"requestedAccessTokenVersion":2},"signInAudience":"AzureADandPersonalMicrosoftAccount"}' -NoNewline
            az rest --method PATCH --url "https://graph.microsoft.com/v1.0/applications/$objectId" `
                --body "@$audienceFile" --output none
        }
        finally {
            Remove-Item $audienceFile
        }
        if (Get-Secret $name) {
            Write-Host "$name already exists. Left as it is."
        }
        else {
            $secret = az ad app credential reset --id $appId --display-name 'App Service sign-in' --years 1 `
                --query password --output tsv
            Set-Secret $name $secret
            Write-Host "$name created. It expires in a year."
        }
        Write-Host "Client ID: $appId"
        Write-Host 'Save it as the GitHub variable OPS_PORTAL_SIGN_IN_CLIENT_ID, then run the Deploy workflow.'
    }

    'AdminApi' {
        # The Azure CLI's own client ID, so the owner can ask for a token with az account get-access-token (M4 design).
        $azureCli = '04b07795-8ddb-461a-bbee-02f9e1bf7b46'
        $displayName = 'order-plane-admin-api'
        $appId = az ad app list --display-name $displayName --query '[0].appId' --output tsv
        if (-not $appId) {
            $appId = az ad app create --display-name $displayName --sign-in-audience AzureADMyOrg --query appId --output tsv
            Write-Host "App registration $displayName created."
        }
        $app = Invoke-Graph GET "https://graph.microsoft.com/v1.0/applications(appId='$appId')" $null

        # An enabled role or scope can't change its ID, so a rerun keeps the ones already there.
        $role = $app.appRoles | Where-Object { $_.value -eq 'Orders.Admin' }
        $roleId = [guid]::NewGuid().ToString()
        if ($role) {
            $roleId = $role.id
        }
        $rerunScope = $app.api.oauth2PermissionScopes | Where-Object { $_.value -eq 'Orders.Rerun' }
        $scopeId = [guid]::NewGuid().ToString()
        if ($rerunScope) {
            $scopeId = $rerunScope.id
        }

        # Version 2 tokens, the role for people and apps, and a scope so the Azure CLI may ask for a token.
        # https://learn.microsoft.com/entra/identity-platform/howto-add-app-roles-in-apps
        $api = @{
            identifierUris = @("api://$appId")
            appRoles       = @(@{
                    id                 = $roleId
                    value              = 'Orders.Admin'
                    displayName        = 'Orders admin'
                    description        = 'Re-run failed orders through the order plane''s admin endpoints.'
                    allowedMemberTypes = @('User', 'Application')
                    isEnabled          = $true
                })
            api            = @{
                requestedAccessTokenVersion = 2
                oauth2PermissionScopes      = @(@{
                        id                      = $scopeId
                        value                   = 'Orders.Rerun'
                        type                    = 'Admin'
                        adminConsentDisplayName = 'Re-run orders'
                        adminConsentDescription = 'Call the order plane''s admin endpoints as the signed-in person.'
                        isEnabled               = $true
                    })
            }
        }
        Invoke-Graph PATCH "https://graph.microsoft.com/v1.0/applications/$($app.id)" $api | Out-Null

        # Pre-authorizing needs the scope saved first, so it's a second call.
        $preAuthorized = @{
            api = @{
                preAuthorizedApplications = @(@{ appId = $azureCli; delegatedPermissionIds = @($scopeId) })
            }
        }
        Invoke-Graph PATCH "https://graph.microsoft.com/v1.0/applications/$($app.id)" $preAuthorized | Out-Null

        # Roles are given on the API's service principal, made here if missing.
        $apiSpId = az ad sp list --filter "appId eq '$appId'" --query '[0].id' --output tsv
        if (-not $apiSpId) {
            $apiSpId = az ad sp create --id $appId --query id --output tsv
        }

        $portalIdentity = az identity show --resource-group $ResourceGroup --name ops-portal-identity --query principalId --output tsv
        Grant-AppRole $apiSpId $roleId $portalIdentity 'the ops portal''s identity'
        $ownerId = az ad signed-in-user show --query id --output tsv
        Grant-AppRole $apiSpId $roleId $ownerId 'you'

        Write-Host "Client ID: $appId"
        Write-Host 'Save it as the GitHub variable ADMIN_API_CLIENT_ID, then run the Deploy workflow.'
    }
}
