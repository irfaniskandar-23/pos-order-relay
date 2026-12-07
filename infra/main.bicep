// The project's Azure resources (architecture §6), all on free tiers (ADR-0008).
// The deploy workflow runs this file after a merge that changes infra/ (ADR-0025 §4).
// The databases and the Service Bus queue arrive later in M1, with the code that uses them.

param location string = resourceGroup().location

// Site and storage names are global in Azure, so each ends with a code unique to this resource group.
var uniqueCode = uniqueString(resourceGroup().id)

// The .NET version has one home, Directory.Build.props (ADR-0001 decision 3). Bicep reads it from
// there, so the apps in Azure run the version they were built for: 'net10.0' gives '10.0'.
var buildProps = loadTextContent('../Directory.Build.props')
var versionStart = indexOf(buildProps, '<DotNetVersion>net') + length('<DotNetVersion>net')
var dotnetVersion = substring(buildProps, versionStart, indexOf(buildProps, '</DotNetVersion>') - versionStart)

// Built-in roles (https://learn.microsoft.com/azure/role-based-access-control/built-in-roles).
// Read, write and delete blobs.
var storageBlobDataOwner = 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b'
// Read secrets, and nothing else.
var keyVaultSecretsUser = '4633458b-17de-408a-b874-0445c86b69e6'

// The token audience: the webhook API's name, the same everywhere (ADR-0022 §1).
var tokenAudience = 'order-plane-webhooks'

// --- Order plane: a Function App on Flex Consumption ---

// Holds the order plane's deployment package and the Functions host's own data.
// Only managed identities get in: account keys are switched off (ADR-0010).
resource storage 'Microsoft.Storage/storageAccounts@2025-01-01' = {
  name: 'posrelay${uniqueCode}'
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }

  resource blobs 'blobServices' = {
    name: 'default'

    resource packages 'containers' = {
      name: 'order-plane-package'
    }
  }
}

// No always-ready instances, so the plan costs nothing while idle (ADR-0008).
resource orderPlanePlan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: 'order-plane-plan'
  location: location
  kind: 'functionapp'
  sku: {
    tier: 'FlexConsumption'
    name: 'FC1'
  }
  properties: {
    reserved: true // Linux
  }
}

resource orderPlane 'Microsoft.Web/sites@2024-11-01' = {
  name: 'order-plane-${uniqueCode}'
  location: location
  kind: 'functionapp,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: orderPlanePlan.id
    httpsOnly: true
    siteConfig: {
      minTlsVersion: '1.2'
    }
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storage.properties.primaryEndpoints.blob}${storage::blobs::packages.name}'
          authentication: {
            type: 'SystemAssignedIdentity'
          }
        }
      }
      scaleAndConcurrency: {
        // A low cap on scale-out, so a flood of requests can't run up a bill (ADR-0008).
        maximumInstanceCount: 10
        // Microsoft's default size. V4 (open questions) decides the final one from measured latency.
        instanceMemoryMB: 2048
      }
      runtime: {
        name: 'dotnet-isolated'
        version: dotnetVersion
      }
    }
  }

  resource settings 'config' = {
    name: 'appsettings'
    properties: {
      // The Functions host signs in to its storage as the app itself, with no key.
      AzureWebJobsStorage__accountName: storage.name
      // The app loads its OAuth clients and signing key from here (ADR-0022 §1).
      KeyVault__Uri: vault.properties.vaultUri
      // Each token names who made it and who it's for.
      Tokens__Issuer: 'https://${orderPlane.properties.defaultHostName}'
      Tokens__Audience: tokenAudience
    }
  }

  // No publish profiles: deploys sign in through Entra ID (ADR-0025 §6).
  resource ftp 'basicPublishingCredentialsPolicies' = {
    name: 'ftp'
    properties: {
      allow: false
    }
  }

  resource scm 'basicPublishingCredentialsPolicies' = {
    name: 'scm'
    properties: {
      allow: false
    }
  }
}

// The app reads its deployment package and keeps the host's data in blobs.
resource orderPlaneReadsStorage 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, orderPlane.id, storageBlobDataOwner)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataOwner)
    principalId: orderPlane.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- Key Vault: the OAuth clients, the signing key and, later, the POS keys (ADR-0022) ---

// Standard tier, the only one without a monthly fee (ADR-0008). Access is by Azure roles, never access policies.
// Purge protection stays off: once on it can't be turned off, and a demo vault must be removable.
// infra/secrets.ps1 writes the secrets; Bicep never holds a secret value.
resource vault 'Microsoft.KeyVault/vaults@2025-05-01' = {
  name: 'posrelay-${uniqueCode}'
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    // The shortest allowed, so a deleted vault frees its name within a week.
    softDeleteRetentionInDays: 7
  }
}

// The order plane reads secrets with its own identity, and can't change them.
resource orderPlaneReadsSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, orderPlane.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: orderPlane.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- Ops portal and mock POS: two web apps on one free F1 plan ---

// This project's own F1 plan, so the apps don't share another project's CPU and memory limits.
resource webAppsPlan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: 'web-apps-plan'
  location: location
  kind: 'linux'
  sku: {
    name: 'F1'
  }
  properties: {
    reserved: true // Linux
  }
}

resource opsPortal 'Microsoft.Web/sites@2024-11-01' = {
  name: 'ops-portal-${uniqueCode}'
  location: location
  kind: 'app,linux'
  properties: {
    serverFarmId: webAppsPlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|${dotnetVersion}'
      minTlsVersion: '1.2'
      alwaysOn: false // F1 can't stay on: the app sleeps when idle (ADR-0008)
    }
  }

  resource ftp 'basicPublishingCredentialsPolicies' = {
    name: 'ftp'
    properties: {
      allow: false
    }
  }

  resource scm 'basicPublishingCredentialsPolicies' = {
    name: 'scm'
    properties: {
      allow: false
    }
  }
}

resource mockPos 'Microsoft.Web/sites@2024-11-01' = {
  name: 'mock-pos-${uniqueCode}'
  location: location
  kind: 'app,linux'
  properties: {
    serverFarmId: webAppsPlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|${dotnetVersion}'
      minTlsVersion: '1.2'
      alwaysOn: false
    }
  }

  resource ftp 'basicPublishingCredentialsPolicies' = {
    name: 'ftp'
    properties: {
      allow: false
    }
  }

  resource scm 'basicPublishingCredentialsPolicies' = {
    name: 'scm'
    properties: {
      allow: false
    }
  }
}
