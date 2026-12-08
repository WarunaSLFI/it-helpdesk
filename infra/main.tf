# Some Azure names must be unique worldwide (database server, Service Bus), so they get a short random suffix.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

locals {
  suffix = random_string.suffix.result
  tags = {
    project    = "it-helpdesk"
    managed_by = "terraform"
  }
}

# A folder for every resource of this project: deleting it deletes everything.
resource "azurerm_resource_group" "main" {
  name     = "rg-${var.name}"
  location = var.location
  tags     = local.tags
}
