# Where the app's console logs (our JSON lines) end up, searchable with KQL.
# The first 5 GB a month are free; the daily cap keeps it far below that.
resource "azurerm_log_analytics_workspace" "main" {
  name                = "log-${var.name}-${local.suffix}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  sku                 = "PerGB2018"
  retention_in_days   = 30  # 31 days are included in the price
  daily_quota_gb      = 0.1 # about 3 GB a month at most
  tags                = local.tags
}
