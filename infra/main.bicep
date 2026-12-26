// Azure deployment sketch: Container Apps for both services, Event Hubs as the Kafka endpoint,
// and Azure Database for PostgreSQL Flexible Server. Images are pushed to a registry you already have.
//
//   az group create -n outbox-orders -l eastus2
//   az deployment group create -g outbox-orders -f infra/main.bicep \
//     -p ordersImage=<registry>/orders-api:<tag> paymentsImage=<registry>/payments-worker:<tag> \
//        postgresAdminPassword=<secret>

@description('Short prefix for resource names.')
param prefix string = 'outboxorders'
param location string = resourceGroup().location
param ordersImage string
param paymentsImage string
@secure()
param postgresAdminPassword string
param postgresAdminUser string = 'appadmin'

var topics = [
  'orders.order-placed.v1'
  'payments.payment-completed.v1'
]

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${prefix}-logs'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource eventHubs 'Microsoft.EventHub/namespaces@2024-01-01' = {
  name: '${prefix}-ehns'
  location: location
  sku: { name: 'Standard', tier: 'Standard', capacity: 1 } // Standard tier or above exposes the Kafka endpoint
  properties: { kafkaEnabled: true }
}

resource hubs 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = [for t in topics: {
  parent: eventHubs
  name: t
  properties: {
    partitionCount: 4
    messageRetentionInDays: 1
  }
}]

resource sendListen 'Microsoft.EventHub/namespaces/authorizationRules@2024-01-01' = {
  parent: eventHubs
  name: 'services'
  properties: { rights: [ 'Send', 'Listen' ] }
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: '${prefix}-pg'
  location: location
  sku: { name: 'Standard_B1ms', tier: 'Burstable' }
  properties: {
    version: '16'
    administratorLogin: postgresAdminUser
    administratorLoginPassword: postgresAdminPassword
    storage: { storageSizeGB: 32 }
  }
}

resource ordersDb 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: postgres
  name: 'orders'
}

resource paymentsDb 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: postgres
  name: 'payments'
}

resource allowAzure 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2024-08-01' = {
  parent: postgres
  name: 'allow-azure-services'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource env 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${prefix}-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

var kafkaBootstrap = '${eventHubs.name}.servicebus.windows.net:9093'
var eventHubsConnection = sendListen.listKeys().primaryConnectionString

func pgConnection(host string, db string, user string, password string) string =>
  'Host=${host};Database=${db};Username=${user};Password=${password};Ssl Mode=Require'

var sharedSecrets = [
  { name: 'eventhubs-connection', value: eventHubsConnection }
]

var kafkaEnv = [
  { name: 'Kafka__BootstrapServers', value: kafkaBootstrap }
  { name: 'Kafka__SaslUsername', value: '$ConnectionString' }
  { name: 'Kafka__SaslPassword', secretRef: 'eventhubs-connection' }
]

resource ordersApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${prefix}-orders-api'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      ingress: { external: true, targetPort: 8080 }
      secrets: concat(sharedSecrets, [
        { name: 'orders-db', value: pgConnection(postgres.properties.fullyQualifiedDomainName, 'orders', postgresAdminUser, postgresAdminPassword) }
      ])
    }
    template: {
      containers: [
        {
          name: 'orders-api'
          image: ordersImage
          env: concat(kafkaEnv, [
            { name: 'ConnectionStrings__Orders', secretRef: 'orders-db' }
            { name: 'Kafka__GroupId', value: 'orders-api' }
          ])
          probes: [
            { type: 'Liveness', httpGet: { path: '/healthz', port: 8080 } }
          ]
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 3 }
    }
  }
}

resource paymentsApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${prefix}-payments'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      secrets: concat(sharedSecrets, [
        { name: 'payments-db', value: pgConnection(postgres.properties.fullyQualifiedDomainName, 'payments', postgresAdminUser, postgresAdminPassword) }
      ])
    }
    template: {
      containers: [
        {
          name: 'payments-worker'
          image: paymentsImage
          env: concat(kafkaEnv, [
            { name: 'ConnectionStrings__Payments', secretRef: 'payments-db' }
            { name: 'Kafka__GroupId', value: 'payments-worker' }
          ])
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 4 }
    }
  }
}

output ordersApiUrl string = 'https://${ordersApp.properties.configuration.ingress.fqdn}'
