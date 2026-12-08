output "app_url" {
  description = "The app's public address."
  value       = local.app_url
}

output "resource_group" {
  value = azurerm_resource_group.main.name
}

output "container_app_name" {
  description = "Used by the GitHub Actions deploy job."
  value       = azurerm_container_app.app.name
}

output "servicebus_namespace" {
  value = "${azurerm_servicebus_namespace.main.name}.servicebus.windows.net"
}

output "database_host" {
  value = azurerm_postgresql_flexible_server.main.fqdn
}

# For the GitHub environment's secrets (AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID).
output "github_deploy_client_id" {
  value = azurerm_user_assigned_identity.github_deploy.client_id
}

output "tenant_id" {
  value = azurerm_user_assigned_identity.github_deploy.tenant_id
}
