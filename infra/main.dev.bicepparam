using './main.bicep'

param environmentName = 'dev'
param containerImage = readEnvironmentVariable('CONTAINER_IMAGE')
param telemetryDbConnectionString = readEnvironmentVariable('TELEMETRY_DB_CONNECTION_STRING')
param aspNetCoreEnvironment = 'Development'
param authEnabled = false
param minReplicas = 0
param maxReplicas = 2