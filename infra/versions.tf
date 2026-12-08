terraform {
  required_version = ">= 1.9"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.0"
    }
    azapi = {
      source  = "Azure/azapi"
      version = "~> 2.0"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
  }

  # State is kept locally in infra/terraform.tfstate (gitignored, it holds the database password).
  # For a team, move it to an Azure Storage account with a `backend "azurerm"` block.
}

provider "azurerm" {
  features {}
  subscription_id = var.subscription_id

  # Only register the resource providers this project uses, not the long default list.
  resource_provider_registrations = "none"
  resource_providers_to_register = [
    "Microsoft.App",
    "Microsoft.ManagedIdentity",
    "Microsoft.OperationalInsights",
    "Microsoft.DBforPostgreSQL",
    "Microsoft.ServiceBus",
    "Microsoft.Consumption",
  ]
}

# Microsoft's provider for the plain Azure Resource Manager API. Used where azurerm has no setting
# yet, such as the Container Apps environment mode.
provider "azapi" {
  subscription_id = var.subscription_id
}
