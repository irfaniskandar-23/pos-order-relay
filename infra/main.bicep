// The project's Azure resources (architecture §6), all on free tiers (ADR-0008).
// The deploy workflow runs this file after a merge that changes infra/ (ADR-0025 §4).
// The ops database arrives later, with the portal. The mock POS keeps its orders in memory (ADR-0021).

param location string = resourceGroup().location

// The SQL admin group made by infra/bootstrap.ps1, passed in by the workflows (ADR-0010 §1).
param sqlAdminGroupId string

@description('The ops portal sign-in app registration\'s client ID, from infra/secrets.ps1 -Action SignIn. Empty: sign-in stays off.')
param opsPortalSignInClientId string = ''

@description('The owner\'s portal user ID, aad|<directory-id>|<object-id>, read from /api/me after signing in (ADR-0023 §2).')
param opsPortalAdminUserId string = ''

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
// Read, write and delete queues and their messages.
var storageQueueDataContributor = '974c5e8b-45b9-4653-ba55-5f855dd0fb88'
// Read secrets, and nothing else.
var keyVaultSecretsUser = '4633458b-17de-408a-b874-0445c86b69e6'
// Send messages, and nothing else.
var serviceBusDataSender = '69a216fc-b8fb-44d8-bc22-1f3c2cd27a39'
// Receive messages, and nothing else.
var serviceBusDataReceiver = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'

// The token audience: the webhook API's name, the same everywhere (ADR-0022 §1).
var tokenAudience = 'order-plane-webhooks'

// --- Order plane: a Function App on Flex Consumption ---

// The order plane's own identity. User-assigned, so Bicep knows its client ID and the deploy can
// create its database user by that ID, with no directory lookup (data model, Databases).
resource orderPlaneIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'order-plane-identity'
  location: location
}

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
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${orderPlaneIdentity.id}': {}
    }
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
            type: 'UserAssignedIdentity'
            userAssignedIdentityResourceId: orderPlaneIdentity.id
          }
        }
      }
      scaleAndConcurrency: {
        // A low cap on scale-out, so a flood of requests can't run up a bill (ADR-0008).
        maximumInstanceCount: 10
        // Microsoft's default size, kept without measuring (ADR-0008, Consequences).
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
      // The Functions host signs in to its storage with the app's identity, with no key
      // (https://learn.microsoft.com/azure/azure-functions/manage-connections#define-connections).
      AzureWebJobsStorage__accountName: storage.name
      AzureWebJobsStorage__credential: 'managedidentity'
      AzureWebJobsStorage__clientId: orderPlaneIdentity.properties.clientId
      // The app's own code signs in to Key Vault with the same identity.
      Identity__ClientId: orderPlaneIdentity.properties.clientId
      // The app loads its OAuth clients and signing key (ADR-0022 §1) and the POS keys (§3) from here.
      KeyVault__Uri: vault.properties.vaultUri
      // Each token names who made it and who it's for.
      Tokens__Issuer: 'https://${orderPlane.properties.defaultHostName}'
      Tokens__Audience: tokenAudience
      // The relay database, signed in to with the app's identity. The longer timeout covers a wake (ADR-0008)
      // (https://learn.microsoft.com/sql/connect/ado-net/connection-options#authentication-options).
      ConnectionStrings__relay: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${relay.name};Authentication=Active Directory Managed Identity;User Id=${orderPlaneIdentity.properties.clientId};Encrypt=True;Connect Timeout=60'
      // The orders queue, signed in to with the app's identity, with no key (ADR-0003 §2). On Linux a
      // setting's name takes only letters, digits and _, so the connection is 'servicebus'
      // (https://learn.microsoft.com/troubleshoot/azure/app-service/faqs-app-service-linux-new#other-questions).
      // No ConnectionStrings__servicebus: the trigger would read a bare host name as a connection string.
      // The processor's trigger (https://learn.microsoft.com/dotnet/api/overview/azure/microsoft.azure.webjobs.extensions.servicebus-readme#identity-based-authentication):
      servicebus__fullyQualifiedNamespace: '${serviceBus.name}.servicebus.windows.net'
      servicebus__credential: 'managedidentity'
      servicebus__clientId: orderPlaneIdentity.properties.clientId
      // The webhook's sender, through Aspire's own setting
      // (https://aspire.dev/integrations/cloud/azure/azure-service-bus/azure-service-bus-connect/).
      Aspire__Azure__Messaging__ServiceBus__servicebus__FullyQualifiedNamespace: '${serviceBus.name}.servicebus.windows.net'
      // The live mock POS. The trailing slash keeps the client's relative 'orders' path (ADR-0003 §7).
      Pos__BaseAddress: 'https://${mockPos.properties.defaultHostName}/'
      // Where the host and the worker send telemetry, and the app's role name there (ADR-0009, decision 3).
      APPLICATIONINSIGHTS_CONNECTION_STRING: appInsights.properties.ConnectionString
      OTEL_SERVICE_NAME: orderPlaneRoleName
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
  // Seeded with the identity: a name once given to another principal can't be reused.
  name: guid(storage.id, orderPlaneIdentity.id, storageBlobDataOwner)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataOwner)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The sweep's request queue lives in the same account: the app posts requests, and the Functions host
// reads them and moves a failing one to its poison queue (ADR-0003 §5)
// (https://learn.microsoft.com/azure/storage/queues/authorize-access-azure-active-directory#assign-azure-roles-for-access-rights).
resource orderPlaneUsesQueues 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, orderPlaneIdentity.id, storageQueueDataContributor)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageQueueDataContributor)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- Key Vault: the OAuth clients, the signing key and the POS keys (ADR-0022) ---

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
  name: guid(vault.id, orderPlaneIdentity.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- The orders queue: Service Bus Basic (ADR-0003 §2) ---

// Basic has queues only: no monthly fee, cents per million operations (ADR-0008).
// Keys are switched off: only Entra ID identities get in (ADR-0010).
resource serviceBus 'Microsoft.ServiceBus/namespaces@2024-01-01' = {
  name: 'posrelay-${uniqueCode}'
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
  }
  properties: {
    disableLocalAuth: true
    minimumTlsVersion: '1.2'
  }

  // The same delivery settings as the AppHost: Basic's defaults, set here so they don't depend on one
  // (https://learn.microsoft.com/azure/templates/microsoft.servicebus/namespaces/queues).
  resource orders 'queues' = {
    name: 'orders'
    properties: {
      lockDuration: 'PT1M'
      maxDeliveryCount: 10
    }
  }

  // The daily check's alert: a message here fires the metric alert below, and expiring after
  // 12 hours clears it (ADR-0003 §10).
  resource dailyCheckAlerts 'queues' = {
    name: 'daily-check-alerts'
    properties: {
      defaultMessageTimeToLive: 'PT12H'
    }
  }
}

// The daily run only sends its alert; nobody reads the queue but the metric.
resource orderPlaneSendsAlerts 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(serviceBus::dailyCheckAlerts.id, orderPlaneIdentity.id, serviceBusDataSender)
  scope: serviceBus::dailyCheckAlerts
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataSender)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The order plane sends to and reads from this one queue, so its two roles cover it and nothing else.
// Not Data Owner: without it the trigger's scaling uses peek estimates, enough for a demo (ADR-0010 §1)
// (https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#scaling-permissions).
resource orderPlaneSendsOrders 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(serviceBus::orders.id, orderPlaneIdentity.id, serviceBusDataSender)
  scope: serviceBus::orders
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataSender)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource orderPlaneReceivesOrders 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(serviceBus::orders.id, orderPlaneIdentity.id, serviceBusDataReceiver)
  scope: serviceBus::orders
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataReceiver)
    principalId: orderPlaneIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- The relay database: Azure SQL free tier (ADR-0008) ---

// Entra sign-in only: no SQL password exists (ADR-0010).
resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: 'posrelay-${uniqueCode}'
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      // A group, so the deployer (migrations, the apps' users, ADR-0026 §3) and the owner (one-off SQL)
      // are both admins. A group admin is named by its object ID (ADR-0010 §1).
      principalType: 'Group'
      login: 'pos-order-relay-sql-admins'
      sid: sqlAdminGroupId
      tenantId: tenant().tenantId
    }
  }

  // "Allow Azure services", so the Function App connects without a network of its own (ADR-0008).
  // The deploy lets its runner in only for the database steps (ADR-0026 §3).
  resource allowAzure 'firewallRules' = {
    name: 'AllowAllWindowsAzureIps'
    properties: {
      startIpAddress: '0.0.0.0'
      endIpAddress: '0.0.0.0'
    }
  }
}

// Free tier: it pauses itself until next month when the free amount runs out, so it can never bill.
// The free tier's auto-pause delay is fixed, so none is set here
// (https://learn.microsoft.com/azure/azure-sql/database/free-tier#considerations-and-limitations).
// Bicep creates it empty: the migrations define what's inside (ADR-0026 §3).
resource relay 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: 'relay'
  location: location
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
  }
}

// Where alerts are e-mailed. Created by infra/bootstrap.ps1, so no address is stored here.
// --- Telemetry: one Application Insights for both apps, told apart by role name (ADR-0008, ADR-0009) ---

// Application Insights is billed through this workspace. The cap spreads the 5 GB free a month over 31 days;
// past it, telemetry stops until the next day instead of billing (https://learn.microsoft.com/azure/azure-monitor/logs/daily-cap).
// Bicep has no decimal literal, so the cap is parsed from text.
resource telemetryWorkspace 'Microsoft.OperationalInsights/workspaces@2025-02-01' = {
  name: 'telemetry-${uniqueCode}'
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 90
    workspaceCapping: {
      dailyQuotaGb: json('0.16')
    }
  }
}

// The order plane's role name in Application Insights; its failure alert filters on it.
var orderPlaneRoleName = 'order-plane'

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'app-insights-${uniqueCode}'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: telemetryWorkspace.id
  }
}

resource alerts 'Microsoft.Insights/actionGroups@2023-01-01' existing = {
  name: 'pos-order-relay-alerts'
}

// Warns when 10% of the month's free amount is left (ADR-0008). Metric alerts on Azure SQL are free
// (https://learn.microsoft.com/azure/azure-sql/database/free-tier#track-free-usage).
resource relayFreeAmountAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'relay-free-amount-low'
  location: 'global'
  properties: {
    description: 'The relay database has used 90% of its free amount for the month. At 0 it pauses until next month.'
    severity: 2
    enabled: true
    scopes: [
      relay.id
    ]
    evaluationFrequency: 'PT1H'
    windowSize: 'PT1H'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'free-amount-remaining'
          metricName: 'free_amount_remaining'
          operator: 'LessThan'
          threshold: 10000
          timeAggregation: 'Minimum'
        }
      ]
    }
    actions: [
      {
        actionGroupId: alerts.id
      }
    ]
  }
}

// The M2 alerts, one time series each, inside the free metric-alert allowance (ADR-0003 §10, ADR-0008)
// (https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-servicebus-namespaces-metrics).
var queueAlerts = [
  {
    name: 'orders-waiting'
    description: 'More than 5 orders have waited on retries or a down POS for 5 minutes without a break.'
    queue: serviceBus::orders.name
    metric: 'ScheduledMessages'
    aggregation: 'Minimum'
    frequency: 'PT1M'
    threshold: 5
  }
  {
    name: 'orders-dead-lettered'
    description: 'An order message was dead-lettered: our own side is failing.'
    queue: serviceBus::orders.name
    metric: 'DeadletteredMessages'
    aggregation: 'Maximum'
    frequency: 'PT5M'
    threshold: 0
  }
  {
    name: 'daily-check-found-something'
    description: 'The daily check found Stuck orders or a store failing too often. The message on daily-check-alerts holds the counts.'
    queue: serviceBus::dailyCheckAlerts.name
    metric: 'ActiveMessages'
    aggregation: 'Maximum'
    frequency: 'PT5M'
    threshold: 0
  }
]

resource queueAlertRules 'Microsoft.Insights/metricAlerts@2018-03-01' = [
  for alert in queueAlerts: {
    name: alert.name
    location: 'global'
    properties: {
      description: alert.description
      severity: 2
      enabled: true
      scopes: [
        serviceBus.id
      ]
      evaluationFrequency: alert.frequency
      windowSize: 'PT5M'
      criteria: {
        'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
        allOf: [
          {
            criterionType: 'StaticThresholdCriterion'
            name: alert.metric
            metricName: alert.metric
            dimensions: [
              {
                name: 'EntityName'
                operator: 'Include'
                values: [
                  alert.queue
                ]
              }
            ]
            operator: 'GreaterThan'
            threshold: alert.threshold
            timeAggregation: alert.aggregation
          }
        ]
      }
      actions: [
        {
          actionGroupId: alerts.id
        }
      ]
    }
  }
]

// Flex Consumption has no platform metric for failed executions, so this watches Application Insights'
// failed requests for the order plane only: one time series, inside the free allowance (ADR-0003 §10)
// (https://learn.microsoft.com/azure/azure-monitor/app/metrics-overview#failed-requests-requestsfailed).
resource functionFailuresAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'order-plane-failures'
  location: 'global'
  properties: {
    description: 'An order plane function failed, such as a sweep, the daily check or a processor run. Search Application Insights for the failed requests.'
    severity: 2
    enabled: true
    scopes: [
      appInsights.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'failed-requests'
          metricName: 'requests/failed'
          dimensions: [
            {
              name: 'cloud/roleName'
              operator: 'Include'
              values: [
                orderPlaneRoleName
              ]
            }
          ]
          operator: 'GreaterThan'
          threshold: 0
          timeAggregation: 'Count'
        }
      ]
    }
    actions: [
      {
        actionGroupId: alerts.id
      }
    ]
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

// The ops portal's own identity, user-assigned for the same reason as the order plane's: the deploy
// creates its database user by client ID (data model, Databases).
resource opsPortalIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'ops-portal-identity'
  location: location
}

resource opsPortal 'Microsoft.Web/sites@2024-11-01' = {
  name: 'ops-portal-${uniqueCode}'
  location: location
  kind: 'app,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${opsPortalIdentity.id}': {}
    }
  }
  properties: {
    // Key Vault references use the system-assigned identity unless told otherwise; the portal has only this one.
    keyVaultReferenceIdentity: opsPortalIdentity.id
    serverFarmId: webAppsPlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|${dotnetVersion}'
      minTlsVersion: '1.2'
      alwaysOn: false // F1 can't stay on: the app sleeps when idle (ADR-0008)
    }
  }

  // The relay database's ops views, read with the portal's identity (ADR-0014 §3). The longer timeout covers a wake (ADR-0008).
  // The sign-in secret is read from Key Vault by App Service, after the role, because a failed read is cached for 24 hours.
  resource settings 'config' = {
    name: 'appsettings'
    dependsOn: [
      opsPortalReadsSecrets
    ]
    properties: union(
      {
        ConnectionStrings__relay: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${relay.name};Authentication=Active Directory Managed Identity;User Id=${opsPortalIdentity.properties.clientId};Encrypt=True;Connect Timeout=60'
        APPLICATIONINSIGHTS_CONNECTION_STRING: appInsights.properties.ConnectionString
        OTEL_SERVICE_NAME: 'ops-portal-api'
      },
      empty(opsPortalSignInClientId) ? {} : {
        MICROSOFT_PROVIDER_AUTHENTICATION_SECRET: '@Microsoft.KeyVault(VaultName=${vault.name};SecretName=OpsPortal--SignInSecret)'
      },
      empty(opsPortalAdminUserId) ? {} : {
        Access__AdminUserIds__0: opsPortalAdminUserId
      }
    )
  }

  // App Service sign-in with any Microsoft account (ADR-0023 §1). Anonymous requests reach the app, which answers 401 on /api.
  // https://learn.microsoft.com/azure/app-service/configure-authentication-provider-aad
  resource signIn 'config' = if (!empty(opsPortalSignInClientId)) {
    name: 'authsettingsV2'
    dependsOn: [
      settings
    ]
    properties: {
      platform: {
        enabled: true
      }
      globalValidation: {
        requireAuthentication: false
        unauthenticatedClientAction: 'AllowAnonymous'
      }
      httpSettings: {
        requireHttps: true
      }
      login: {
        tokenStore: {
          enabled: false
        }
      }
      identityProviders: {
        azureActiveDirectory: {
          enabled: true
          registration: {
            clientId: opsPortalSignInClientId
            clientSecretSettingName: 'MICROSOFT_PROVIDER_AUTHENTICATION_SECRET'
            openIdIssuer: '${environment().authentication.loginEndpoint}common/v2.0'
          }
        }
      }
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

// The ops portal reads its sign-in secret from Key Vault, and can't change it.
resource opsPortalReadsSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, opsPortalIdentity.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: opsPortalIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource mockPos 'Microsoft.Web/sites@2024-11-01' = {
  name: 'mock-pos-${uniqueCode}'
  location: location
  kind: 'app,linux'
  // App Service resolves Key Vault references with this identity by default
  // (https://learn.microsoft.com/azure/app-service/app-service-key-vault-references#grant-your-app-access-to-a-key-vault).
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: webAppsPlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|${dotnetVersion}'
      minTlsVersion: '1.2'
      alwaysOn: false
    }
  }

  // The POS key the mock accepts, read from Key Vault by App Service: the code only reads configuration (ADR-0022 §3).
  // Customer 1042 is the data model's example; infra/secrets.ps1 -Action PosKey creates the key.
  // The switch key guards the failure switches; infra/secrets.ps1 -Action SwitchKey creates it (M2).
  // After the role, so App Service can read the secret on its first try: a failed read is cached for 24 hours.
  resource settings 'config' = {
    name: 'appsettings'
    dependsOn: [
      mockPosReadsSecrets
    ]
    properties: {
      PosKeys__1042: '@Microsoft.KeyVault(VaultName=${vault.name};SecretName=PosKeys--1042)'
      MockPos__SwitchKey: '@Microsoft.KeyVault(VaultName=${vault.name};SecretName=MockPos--SwitchKey)'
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

// The mock POS reads its key from Key Vault, and can't change it.
resource mockPosReadsSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, mockPos.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: mockPos.identity.principalId
    principalType: 'ServicePrincipal'
  }
}
