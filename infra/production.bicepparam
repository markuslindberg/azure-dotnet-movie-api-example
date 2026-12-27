using './main.bicep'

param target = {
  name: 'production'
  alertEmail: readEnvironmentVariable('ALERT_EMAIL')
}
param appClientId = readEnvironmentVariable('API_CLIENT_ID')
param adminObjectId = readEnvironmentVariable('BOOTSTRAP_OBJECT_ID')
