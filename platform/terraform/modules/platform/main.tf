data "azurerm_client_config" "me" {}

# Service Bus, Key Vault and SQL names are global across Azure; a suffix avoids collisions on forks.
resource "random_string" "suffix" {
  length  = 5
  special = false
  upper   = false
}

locals {
  global = "${var.name}-${random_string.suffix.result}"
}

resource "azurerm_resource_group" "this" {
  name     = "rg-${var.name}"
  location = var.location
  tags     = var.tags
}

resource "azurerm_log_analytics_workspace" "this" {
  name                = "log-${var.name}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  sku                 = "PerGB2018"
  retention_in_days   = 30
  daily_quota_gb      = 0.1 # stay inside the free 5 GB/month
}

resource "azurerm_application_insights" "this" {
  name                = "appi-${var.name}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  workspace_id        = azurerm_log_analytics_workspace.this.id
  application_type    = "web"
}

resource "azurerm_container_app_environment" "this" {
  name                       = "cae-${var.name}"
  location                   = var.location
  resource_group_name        = azurerm_resource_group.this.name
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id
}

resource "azurerm_servicebus_namespace" "this" {
  name                = "sb-${local.global}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  sku                 = "Basic" # queues + DLQ, cheapest tier
  local_auth_enabled  = false   # managed identity only, no connection-string keys
  minimum_tls_version = "1.2"
  identity {
    type = "SystemAssigned"
  }
}

resource "azurerm_servicebus_queue" "this" {
  for_each           = toset(var.queues)
  name               = each.value
  namespace_id       = azurerm_servicebus_namespace.this.id
  max_delivery_count = var.max_delivery_count
  lock_duration      = "PT30S" # same as the local emulator; worker backoff stays under it
}

resource "azurerm_key_vault" "this" {
  name                       = substr(replace("kv-${local.global}", "_", "-"), 0, 24)
  location                   = var.location
  resource_group_name        = azurerm_resource_group.this.name
  tenant_id                  = data.azurerm_client_config.me.tenant_id
  sku_name                   = "standard"
  rbac_authorization_enabled = true
  purge_protection_enabled   = false
  soft_delete_retention_days = 7
}

# The identity running Terraform (CI via OIDC) writes secrets; apps only read them.
resource "azurerm_role_assignment" "deployer_kv" {
  scope                = azurerm_key_vault.this.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = data.azurerm_client_config.me.object_id
}

# Azure RBAC takes up to a couple of minutes to propagate; without this the
# first apply usually fails with 403 when writing the secret.
resource "time_sleep" "kv_rbac" {
  create_duration = "90s"
  depends_on      = [azurerm_role_assignment.deployer_kv]
}

resource "azurerm_key_vault_secret" "appi" {
  name            = "appinsights-connection-string"
  value           = azurerm_application_insights.this.connection_string
  key_vault_id    = azurerm_key_vault.this.id
  content_type    = "text/plain"
  expiration_date = "2027-12-31T00:00:00Z"
  depends_on      = [time_sleep.kv_rbac]
}

resource "azurerm_user_assigned_identity" "sql_admin" {
  name                = "id-${var.name}-sqladmin"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
}

resource "azurerm_mssql_server" "this" {
  name                          = "sql-${local.global}"
  location                      = var.sql_location
  resource_group_name           = azurerm_resource_group.this.name
  version                       = "12.0"
  minimum_tls_version           = "1.2"
  public_network_access_enabled = true # Container Apps consumption has no private egress on free tier
  azuread_administrator {
    login_username              = azurerm_user_assigned_identity.sql_admin.name
    object_id                   = azurerm_user_assigned_identity.sql_admin.principal_id
    azuread_authentication_only = true # no SQL passwords anywhere
  }
}

resource "azurerm_mssql_firewall_rule" "azure" {
  name             = "allow-azure-services"
  server_id        = azurerm_mssql_server.this.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_mssql_database" "this" {
  name                        = "haulpath"
  server_id                   = azurerm_mssql_server.this.id
  sku_name                    = "GP_S_Gen5_1" # serverless; use with the Azure SQL free offer
  min_capacity                = 0.5
  auto_pause_delay_in_minutes = 60
  max_size_gb                 = 32
  storage_account_type        = "Local" # geo-redundant backups aren't offered in denmarkeast; local is cheaper too
}
