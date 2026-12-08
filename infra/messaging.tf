# The queue for ticket notifications. Basic tier: queues only (no topics), $0.05 per million operations.
resource "azurerm_servicebus_namespace" "main" {
  name                = "sb-${var.name}-${local.suffix}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  sku                 = "Basic"

  # No connection strings or keys at all: the app signs in with its managed identity (Microsoft Entra ID).
  local_auth_enabled  = false
  minimum_tls_version = "1.2"

  tags = local.tags
}

resource "azurerm_servicebus_queue" "ticket_notifications" {
  name         = "ticket-notifications"
  namespace_id = azurerm_servicebus_namespace.main.id

  # Same rule as the in-memory queue: 5 tries, then the dead-letter queue (ticket-notifications/$deadletterqueue).
  max_delivery_count = 5
  # How long the worker may hold a message before it is handed out again.
  lock_duration = "PT1M"
  # Messages nobody handled in 14 days go to the dead-letter queue instead of disappearing.
  default_message_ttl                  = "P14D"
  dead_lettering_on_message_expiration = true
}

# The app may send to and receive from this one queue, and nothing else.
resource "azurerm_role_assignment" "app_sends" {
  scope                = azurerm_servicebus_queue.ticket_notifications.id
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = azurerm_container_app.app.identity[0].principal_id
}

resource "azurerm_role_assignment" "app_receives" {
  scope                = azurerm_servicebus_queue.ticket_notifications.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = azurerm_container_app.app.identity[0].principal_id
}
