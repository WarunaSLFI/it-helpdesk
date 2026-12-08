# The smallest PostgreSQL server: Burstable B1ms (1 vCPU, 2 GB RAM) with 32 GB storage.
# Azure for Students includes 750 hours a month of exactly this for 12 months (= always on, for free).
resource "random_password" "db" {
  length = 32
  # No ; or quotes: the password goes into a key=value connection string.
  override_special = "-_.~"
}

resource "azurerm_postgresql_flexible_server" "main" {
  name                = "psql-${var.name}-${local.suffix}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  version             = "17" # same major version as docker-compose and CI

  sku_name     = "B_Standard_B1ms"
  storage_mb   = 32768
  storage_tier = "P4"

  administrator_login    = "helpdesk_admin"
  administrator_password = random_password.db.result

  backup_retention_days        = 7
  geo_redundant_backup_enabled = false

  # Reachable over the internet, but only from Azure services (firewall rule below), with TLS and a strong password.
  # A private network would be safer but adds a VNet and a private DNS zone: not worth it for a demo.
  public_network_access_enabled = true

  tags = local.tags

  lifecycle {
    # Azure picks an availability zone; don't move the server if it differs on the next plan.
    ignore_changes = [zone]
  }
}

resource "azurerm_postgresql_flexible_server_database" "helpdesk" {
  name      = "helpdesk"
  server_id = azurerm_postgresql_flexible_server.main.id
  charset   = "UTF8"
  collation = "en_US.utf8"
}

# 0.0.0.0 is Azure's special value for "allow connections from Azure services" (like our container app).
resource "azurerm_postgresql_flexible_server_firewall_rule" "azure_services" {
  name             = "AllowAzureServices"
  server_id        = azurerm_postgresql_flexible_server.main.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

locals {
  # Key=value format with TLS required. The app reads it from DATABASE_URL.
  database_connection_string = join(";", [
    "Host=${azurerm_postgresql_flexible_server.main.fqdn}",
    "Database=${azurerm_postgresql_flexible_server_database.helpdesk.name}",
    "Username=${azurerm_postgresql_flexible_server.main.administrator_login}",
    "Password=${random_password.db.result}",
    "SSL Mode=Require",
  ])
}
