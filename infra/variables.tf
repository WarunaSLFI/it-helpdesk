variable "subscription_id" {
  description = "The Azure subscription to deploy into (az account show --query id -o tsv)."
  type        = string
}

variable "subscription_name" {
  description = "Safety check: plan and apply stop if the subscription above has a different name, so nothing lands in the wrong one."
  type        = string
  default     = "Azure for Students"
}

variable "location" {
  description = "Azure region. Azure for Students only allows a few regions per subscription (here: Poland Central, Belgium Central, Norway East, Austria East, Switzerland North). Poland Central has every service we need at the lowest price."
  type        = string
  default     = "polandcentral"
}

variable "name" {
  description = "Short name used in every resource name."
  type        = string
  default     = "helpdesk"

  validation {
    condition     = can(regex("^[a-z][a-z0-9]{2,11}$", var.name))
    error_message = "Use 3-12 lowercase letters or digits, starting with a letter."
  }
}

variable "container_image" {
  description = "The app's Docker image. GitHub Actions pushes it to ghcr.io and updates the app; Terraform only sets the first one."
  type        = string
  default     = "ghcr.io/warunaslfi/it-helpdesk:latest"
}

variable "monthly_budget" {
  description = "Monthly budget in the subscription's currency (USD on Azure for Students). Alerts at 50%, 80% and 100%."
  type        = number
  default     = 10
}

variable "budget_alert_emails" {
  description = "Who gets the budget alert emails. Set in terraform.tfvars (not committed)."
  type        = list(string)

  validation {
    condition     = length(var.budget_alert_emails) > 0
    error_message = "Give at least one email address for budget alerts."
  }
}

variable "budget_start_date" {
  description = "First day of the first budget month, e.g. 2026-12-01. Must be the first of a month."
  type        = string
  default     = "2026-12-01"

  validation {
    condition     = can(regex("^\\d{4}-\\d{2}-01$", var.budget_start_date))
    error_message = "Use the first day of a month, like 2026-12-01."
  }
}

variable "github_oidc_subject_prefix" {
  description = <<-EOT
    The start of the "sub" claim in this repository's GitHub OIDC tokens. This repository uses GitHub's
    immutable format, which adds the owner and repository ids (a renamed or re-created repository with the
    same name gets different ids, so it can't take over the trust). Read it with:
    gh api repos/<owner>/<repo>/actions/oidc/customization/sub --jq .sub_claim_prefix
  EOT
  type        = string
  default     = "repo:WarunaSLFI@230442048/it-helpdesk@1481434254"
}

variable "github_environment" {
  description = "GitHub environment the deploy job runs in. Only that environment's runs may sign in to Azure."
  type        = string
  default     = "production"
}
