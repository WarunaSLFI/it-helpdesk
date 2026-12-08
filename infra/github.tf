# How GitHub Actions deploys without any stored password (OIDC).
#
# GitHub gives each workflow run a short-lived signed token that says "this is repo X (id ...), environment Y".
# Azure is told to trust exactly that token (the federated credential below) and lets it act as this identity.
# Nothing long-lived is stored in GitHub: only the identity's ids, which are useless on their own.
#
# A user-assigned managed identity is used instead of an Entra ID app registration: it lives in this
# subscription's resource group, so nothing is created in the (university-managed) directory.
resource "azurerm_user_assigned_identity" "github_deploy" {
  name                = "id-${var.name}-github-deploy"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

# Only runs that use the GitHub environment (protected to the main branch) can sign in.
resource "azurerm_federated_identity_credential" "github_deploy" {
  name                = "github-${var.github_environment}"
  resource_group_name = azurerm_resource_group.main.name
  parent_id           = azurerm_user_assigned_identity.github_deploy.id
  audience            = ["api://AzureADTokenExchange"]
  issuer              = "https://token.actions.githubusercontent.com"
  subject             = "${var.github_oidc_subject_prefix}:environment:${var.github_environment}"
}

# Allowed to update container apps in this resource group (new image = new revision), and nothing else:
# no access to the database, Service Bus, the budget or other resource groups.
resource "azurerm_role_assignment" "github_deploys_app" {
  scope                = azurerm_resource_group.main.id
  role_definition_name = "Container Apps Contributor"
  principal_id         = azurerm_user_assigned_identity.github_deploy.principal_id
}
