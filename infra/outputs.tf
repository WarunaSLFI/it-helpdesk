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
