resource "azurerm_user_assigned_identity" "this" {
  name                = "id-${var.name}"
  location            = var.platform.location
  resource_group_name = var.platform.resource_group_name
}

resource "azurerm_role_assignment" "servicebus" {
  for_each             = toset(var.servicebus_roles)
  scope                = var.platform.servicebus_namespace_id
  role_definition_name = each.value
  principal_id         = azurerm_user_assigned_identity.this.principal_id
}

resource "azurerm_role_assignment" "kv" {
  scope                = var.platform.key_vault_id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.this.principal_id
}

# Wait for the identity's role assignments to propagate before the app tries to
# read its Key Vault secret references (otherwise provisioning fails on first apply).
resource "time_sleep" "rbac" {
  create_duration = "90s"
  depends_on      = [azurerm_role_assignment.servicebus, azurerm_role_assignment.kv]
}

resource "azurerm_container_app" "this" {
  name                         = var.name
  container_app_environment_id = var.platform.container_app_environment_id
  resource_group_name          = var.platform.resource_group_name
  revision_mode                = "Single" # express environments (Azure for Students) reject Multiple; roll back by redeploying a previous image tag

  identity {
    type         = "UserAssigned"
    identity_ids = concat([azurerm_user_assigned_identity.this.id], var.extra_identity_ids)
  }

  dynamic "secret" {
    for_each = nonsensitive(toset(keys(var.secret_env)))
    content {
      name  = lower(replace(secret.value, "_", "-"))
      value = var.secret_env[secret.value]
    }
  }

  template {
    min_replicas = var.min_replicas
    max_replicas = var.max_replicas
    container {
      name   = var.name
      image  = var.image
      cpu    = 0.25
      memory = "0.5Gi"
      env {
        name  = "AZURE_CLIENT_ID"
        value = azurerm_user_assigned_identity.this.client_id
      }
      dynamic "env" {
        for_each = var.env
        content {
          name  = env.key
          value = env.value
        }
      }
      dynamic "env" {
        for_each = nonsensitive(toset(keys(var.secret_env)))
        content {
          name        = env.value
          secret_name = lower(replace(env.value, "_", "-"))
        }
      }
      dynamic "liveness_probe" {
        for_each = var.ingress_port == null ? [] : [1]
        content {
          transport = "HTTP"
          port      = var.ingress_port
          path      = "/healthz"
        }
      }
      dynamic "readiness_probe" {
        for_each = var.ingress_port == null ? [] : [1]
        content {
          transport = "HTTP"
          port      = var.ingress_port
          path      = "/healthz"
        }
      }
    }
  }

  dynamic "ingress" {
    for_each = var.ingress_port == null ? [] : [1]
    content {
      external_enabled = true
      target_port      = var.ingress_port
      traffic_weight {
        latest_revision = true
        percentage      = 100
      }
    }
  }

  depends_on = [time_sleep.rbac]
}
