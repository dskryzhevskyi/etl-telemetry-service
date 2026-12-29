using './main.bicep'

param environmentName = 'prod'
param containerImage = readEnvironmentVariable('CONTAINER_IMAGE')
param telemetryDbConnectionString = readEnvironmentVariable('TELEMETRY_DB_CONNECTION_STRING')
param aspNetCoreEnvironment = 'Production'
param authEnabled = true
param authAuthority = readEnvironmentVariable('AUTH_AUTHORITY')
param authAudience = readEnvironmentVariable('AUTH_AUDIENCE')
param minReplicas = 1
param maxReplicas = 5