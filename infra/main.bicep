targetScope = 'resourceGroup'

param location string = resourceGroup().location

@discriminator('name')
type deploymentTarget = {
  name: 'demo'
  alertEmail: string?
} | {
  name: 'staging'
  @minLength(5)
  alertEmail: string
} | {
  name: 'production'
  @minLength(5)
  alertEmail: string
}

param target deploymentTarget = { name: 'demo' }

@minLength(36)
@maxLength(36)
param appClientId string

@description('Object ID of the bootstrap enterprise application, not its client ID.')
@minLength(36)
@maxLength(36)
param adminObjectId string

var paid = target.name != 'demo'
var suffix = paid ? '${target.name}-${uniqueString(resourceGroup().id)}' : uniqueString(resourceGroup().id)
var tags = { workload: 'movies-api', environment: target.name }
var tenantId = tenant().tenantId

resource server 'Microsoft.Sql/servers@2023-08-01' = {
  name: 'sql-movies-${suffix}'
  location: location
  tags: tags
  properties: {
    version: '12.0'
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Application'
      login: 'movies-bootstrap'
      sid: adminObjectId
      tenantId: tenantId
      azureADOnlyAuthentication: true
    }
  }
}

resource db 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: server
  name: 'movies'
  location: location
  tags: tags
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    minCapacity: json('0.5')
    autoPauseDelay: paid ? -1 : 60
    maxSizeBytes: 34359738368
    requestedBackupStorageRedundancy: 'Local'
    ...(!paid ? {
      useFreeLimit: true
      freeLimitExhaustionBehavior: 'AutoPause'
    } : {})
  }
}

resource logs 'Microsoft.OperationalInsights/workspaces@2025-02-01' = {
  name: 'log-movies-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-movies-${suffix}'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    IngestionMode: 'LogAnalytics'
    WorkspaceResourceId: logs.id
  }
}

resource plan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: 'asp-movies-${suffix}'
  location: location
  tags: tags
  sku: paid ? { name: 'B1', tier: 'Basic' } : { name: 'F1', tier: 'Free' }
}

resource runtime 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-movies-${suffix}'
  location: location
  tags: tags
}

resource app 'Microsoft.Web/sites@2024-11-01' = {
  name: 'app-movies-${suffix}'
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${runtime.id}': {}
    }
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      alwaysOn: paid
      minTlsVersion: '1.2'
      scmMinTlsVersion: '1.2'
      ftpsState: 'Disabled'
      netFrameworkVersion: 'v10.0'
      appSettings: [
        {
          name: 'ConnectionStrings__Movies'
          value: 'Server=tcp:${server.properties.fullyQualifiedDomainName},1433;Database=${db.name};Authentication=Active Directory Managed Identity;User Id=${runtime.properties.clientId};Encrypt=True;TrustServerCertificate=False;Connect Timeout=30'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: insights.properties.ConnectionString
        }
        {
          name: 'WEBSITE_AUTH_AAD_ALLOWED_TENANTS'
          value: tenantId
        }
      ]
    }
  }
}

// Bearer validation only: no interactive sign-in or client secret.
resource authSettings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: app
  name: 'authsettingsV2'
  properties: {
    globalValidation: {
      requireAuthentication: true
      unauthenticatedClientAction: 'Return401'
    }
    platform: { enabled: true }
    identityProviders: {
      azureActiveDirectory: {
        enabled: true
        registration: {
          clientId: appClientId
          openIdIssuer: '${environment().authentication.loginEndpoint}${tenantId}/v2.0'
        }
        validation: {
          allowedAudiences: [
            'api://${appClientId}'
            appClientId
          ]
        }
      }
    }
  }
}

module monitoring './monitoring.bicep' = if (paid) {
  params: {
    location: location
    stage: target.name
    email: target.?alertEmail ?? ''
    appId: app.id
    appHost: app.properties.defaultHostName
    databaseId: db.id
    insightsId: insights.id
  }
  dependsOn: [authSettings]
}

output deployedTarget string = target.name
output groupId string = resourceGroup().id
output audience string = appClientId
// The pipeline syncs demo egress; operators review paid targets.
output outboundIps string = app.properties.outboundIpAddresses
output appName string = app.name
output appUrl string = 'https://${app.properties.defaultHostName}'
output runtimeId string = runtime.properties.clientId
output sqlHost string = server.properties.fullyQualifiedDomainName
output serverName string = server.name
