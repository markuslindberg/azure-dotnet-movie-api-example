param location string
param stage string
@minLength(5)
param email string
param appId string
param appHost string
param databaseId string
param insightsId string

var prefix = 'movies-${stage}'
var tags = { workload: 'movies-api', environment: stage }

resource onCall 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: '${prefix}-on-call'
  location: 'global'
  tags: tags
  properties: {
    groupShortName: 'mv${stage}'
    enabled: true
    emailReceivers: [
      {
        name: 'on-call'
        emailAddress: email
        useCommonAlertSchema: true
      }
    ]
  }
}

var rules = [
  {
    metric: 'Http5xx'
    scope: appId
    namespace: 'Microsoft.Web/sites'
    aggregation: 'Total'
    threshold: 5
    severity: 1
    description: 'Check failed requests in Application Insights and correlate with the latest deployment.'
  }
  {
    metric: 'HttpResponseTime'
    scope: appId
    namespace: 'Microsoft.Web/sites'
    aggregation: 'Average'
    threshold: 2
    severity: 2
    description: 'Average latency reached two seconds. Compare request traces with SQL dependency duration.'
  }
  {
    metric: 'cpu_percent'
    scope: databaseId
    namespace: 'Microsoft.Sql/servers/databases'
    aggregation: 'Average'
    threshold: 85
    severity: 2
    description: 'SQL CPU saturation. Review top queries and recent plan changes in Query Store.'
  }
]

resource alerts 'Microsoft.Insights/metricAlerts@2018-03-01' = [for rule in rules: {
  name: '${prefix}-${rule.metric}'
  location: 'global'
  tags: tags
  properties: {
    description: rule.description
    severity: rule.severity
    enabled: true
    scopes: [rule.scope]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: rule.metric
          criterionType: 'StaticThresholdCriterion'
          metricNamespace: rule.namespace
          metricName: rule.metric
          timeAggregation: rule.aggregation
          operator: 'GreaterThanOrEqual'
          threshold: rule.threshold
        }
      ]
    }
    actions: [{ actionGroupId: onCall.id }]
  }
}]

// Probe the protected ingress without credentials, not the authenticated SQL readiness route.
resource probe 'Microsoft.Insights/webtests@2022-06-15' = {
  name: '${prefix}-ingress'
  location: location
  kind: 'standard'
  tags: {
    ...tags
    'hidden-link:${insightsId}': 'Resource'
  }
  properties: {
    SyntheticMonitorId: '${prefix}-ingress'
    Name: '${prefix}-ingress'
    Kind: 'standard'
    Enabled: true
    Frequency: 300
    Timeout: 30
    RetryEnabled: true
    Locations: [
      { Id: 'us-va-ash-azr' }
      { Id: 'us-ca-sjc-azr' }
      { Id: 'emea-nl-ams-azr' }
      { Id: 'emea-gb-db3-azr' }
      { Id: 'apac-sg-sin-azr' }
    ]
    Request: {
      RequestUrl: 'https://${appHost}/health/live'
      HttpVerb: 'GET'
      FollowRedirects: false
    }
    ValidationRules: {
      ExpectedHttpStatusCode: 401
      SSLCheck: true
    }
  }
}

resource availability 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: '${prefix}-availability'
  location: 'global'
  tags: tags
  properties: {
    description: 'Check DNS, TLS and Easy Auth; anonymous liveness must return 401. Verify authenticated readiness separately.'
    severity: 1
    enabled: true
    scopes: [probe.id, insightsId]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.WebtestLocationAvailabilityCriteria'
      webTestId: probe.id
      componentId: insightsId
      failedLocationCount: 3
    }
    actions: [{ actionGroupId: onCall.id }]
  }
}
