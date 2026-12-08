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

# The subscription the provider is actually connected to.
data "azurerm_subscription" "current" {}

# A folder for every resource of this project: deleting it deletes everything.
resource "azurerm_resource_group" "main" {
  name     = "rg-${var.name}"
  location = var.location
  tags     = local.tags

  lifecycle {
    # Every other resource is inside this group, so this check guards them all.
    precondition {
      condition     = data.azurerm_subscription.current.display_name == var.subscription_name
      error_message = "Wrong subscription: connected to \"${data.azurerm_subscription.current.display_name}\", expected \"${var.subscription_name}\". Check subscription_id in terraform.tfvars."
    }
  }
}
