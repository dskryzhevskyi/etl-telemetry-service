@description('Azure region for all resources.')
param location string = resourceGroup().location

@description('Deployment environment name (dev, test, prod).')
@allowed([
  'dev'
  'test'
  'prod'
])
param environmentName string = 'dev'

@description('Base name prefix for resources.')
param appName string = 'etl-telemetry-api'

@description('Container image reference (immutable digest recommended, e.g. ghcr.io/owner/repo@sha256:...).')
param containerImage string

@description('PostgreSQL connection string stored as a Container App secret.')
@secure()
param telemetryDbConnectionString string

@description('ASPNETCORE_ENVIRONMENT value.')
param aspNetCoreEnvironment string = 'Production'

@description('Optional OpenTelemetry OTLP endpoint (empty disables OTLP export).')
param otlpEndpoint string = ''

@description('Enable JWT Bearer authentication for /api/* endpoints.')
param authEnabled bool = false

@description('OIDC/JWT issuer authority (required when authEnabled is true).')
param authAuthority string = ''

@description('Expected JWT audience (required when authEnabled is true).')
param authAudience string = ''

@description('Minimum number of container replicas.')
@minValue(0)
@maxValue(10)
param minReplicas int = 1

@description('Maximum number of container replicas.')
@minValue(1)
@maxValue(20)
param maxReplicas int = 3

var suffix = '${appName}-${environmentName}'
var logAnalyticsName = 'log-${suffix}'
var containerEnvName = 'cae-${suffix}'
var containerAppName = 'ca-${suffix}'

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

resource containerAppEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: containerEnvName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

resource containerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: containerAppName
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'http'
        allowInsecure: false
      }
      secrets: [
        {
          name: 'telemetry-db-connection-string'
          value: telemetryDbConnectionString
        }
      ]
    }
    template: {
      containers: [
        {
          name: appName
          image: containerImage
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: [
            {
              name: 'ASPNETCORE_ENVIRONMENT'
              value: aspNetCoreEnvironment
            }
            {
              name: 'ASPNETCORE_HTTP_PORTS'
              value: '8080'
            }
            {
              name: 'ConnectionStrings__TelemetryDb'
              secretRef: 'telemetry-db-connection-string'
            }
            {
              name: 'Auth__Enabled'
              value: string(authEnabled)
            }
            {
              name: 'Auth__Authority'
              value: authAuthority
            }
            {
              name: 'Auth__Audience'
              value: authAudience
            }
            {
              name: 'OTEL_EXPORTER_OTLP_ENDPOINT'
              value: otlpEndpoint
            }
          ]
          probes: [
            {
              type: 'Readiness'
              httpGet: {
                path: '/health'
                port: 8080
              }
              initialDelaySeconds: 5
              periodSeconds: 10
              timeoutSeconds: 3
              failureThreshold: 3
            }
            {
              type: 'Liveness'
              httpGet: {
                path: '/health'
                port: 8080
              }
              initialDelaySeconds: 15
              periodSeconds: 30
              timeoutSeconds: 3
              failureThreshold: 3
            }
          ]
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          {
            name: 'http-concurrency'
            http: {
              metadata: {
                concurrentRequests: '50'
              }
            }
          }
        ]
      }
    }
  }
}

output containerAppName string = containerApp.name
output containerAppFqdn string = containerApp.properties.configuration.ingress.fqdn
output appUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}'