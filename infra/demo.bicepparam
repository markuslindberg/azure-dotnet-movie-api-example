using './main.bicep'

param target = { name: 'demo' }
param appClientId = readEnvironmentVariable('API_CLIENT_ID')
param adminObjectId = readEnvironmentVariable('BOOTSTRAP_OBJECT_ID')
