# The "cluster" the app runs in, created with azapi so its mode can be set explicitly.
#
# Without a mode, Azure created this environment in "Express" mode, which doesn't support
# system-assigned managed identities: deploys were rejected and the app couldn't sign in to
# Service Bus. "WorkloadProfiles" is the standard mode, with the serverless Consumption profile
# (billed per second, scales to zero, same free monthly grant).
resource "azapi_resource" "container_app_env" {
  type      = "Microsoft.App/managedEnvironments@2026-07-01"
  name      = "cae-${var.name}-std"
  parent_id = azurerm_resource_group.main.id
  location  = azurerm_resource_group.main.location
  tags      = local.tags

  body = {
    properties = {
      environmentMode = "WorkloadProfiles"
      workloadProfiles = [
        {
          name                = "Consumption"
          workloadProfileType = "Consumption"
        }
      ]
      appLogsConfiguration = {
        destination = "log-analytics"
        logAnalyticsConfiguration = {
          customerId = azurerm_log_analytics_workspace.main.workspace_id
        }
      }
    }
  }

  # The workspace key is a secret: kept out of plan output.
  sensitive_body = {
    properties = {
      appLogsConfiguration = {
        logAnalyticsConfiguration = {
          sharedKey = azurerm_log_analytics_workspace.main.primary_shared_key
        }
      }
    }
  }

  response_export_values = ["properties.defaultDomain"]
}

locals {
  app_name = "ca-${var.name}"
  # Known before the app exists, so the app can put its own address in email links.
  app_url = "https://${local.app_name}.${azapi_resource.container_app_env.output.properties.defaultDomain}"
}

# The app itself: the same Docker image as on Railway (API + Angular files).
resource "azurerm_container_app" "app" {
  name                         = local.app_name
  resource_group_name          = azurerm_resource_group.main.name
  container_app_environment_id = azapi_resource.container_app_env.id
  revision_mode                = "Single"
  workload_profile_name        = "Consumption" # serverless: billed per second, scales to zero
  tags                         = local.tags

  # An identity for the app, used to reach Service Bus without any password.
  identity {
    type = "SystemAssigned"
  }

  secret {
    name  = "database-url"
    value = local.database_connection_string
  }

  ingress {
    external_enabled = true
    target_port      = 8080
    transport        = "http" # HTTP/1.1, which carries WebSockets (SignalR); Azure stores "auto" as this
    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    # 0: sleeps when nobody uses it (free). 1 at most: SignalR keeps live connections in one app's memory,
    # so a second copy would miss updates without a backplane (Azure SignalR Service, ~$50/month).
    min_replicas = 0
    max_replicas = 1

    # Wake up and add capacity by HTTP traffic (Azure's default rule, written out so the plan stays clean).
    http_scale_rule {
      name                = "http-scaler"
      concurrent_requests = "10"
    }

    container {
      name   = "app"
      image  = var.container_image
      cpu    = 0.25
      memory = "0.5Gi"

      env {
        name        = "DATABASE_URL"
        secret_name = "database-url"
      }
      env {
        name  = "ASPNETCORE_ENVIRONMENT"
        value = "Production"
      }
      env {
        name  = "Email__AppUrl"
        value = local.app_url
      }
      # Read by the Service Bus queue code (next PR). Only names, no secrets: access comes from the managed identity.
      env {
        name  = "Messaging__ServiceBus__Namespace"
        value = "${azurerm_servicebus_namespace.main.name}.servicebus.windows.net"
      }
      env {
        name  = "Messaging__ServiceBus__QueueName"
        value = azurerm_servicebus_queue.ticket_notifications.name
      }

      # The app runs database migrations on start, so give it time before checking it.
      startup_probe {
        transport               = "HTTP"
        path                    = "/api/health"
        port                    = 8080
        interval_seconds        = 5
        failure_count_threshold = 24
      }
      liveness_probe {
        transport = "HTTP"
        path      = "/api/health"
        port      = 8080
      }
    }
  }

  lifecycle {
    # GitHub Actions deploys new images; Terraform must not roll them back.
    ignore_changes = [
      template[0].container[0].image,
      # Values Azure fills in or reports differently from what the provider sends. They don't change behaviour,
      # but without this every plan would show them as changes.
      ingress[0].traffic_weight,
      template[0].cooldown_period_in_seconds,
      template[0].polling_interval_in_seconds,
      template[0].container[0].liveness_probe[0].transport,
      template[0].container[0].startup_probe[0].transport,
    ]
  }
}
