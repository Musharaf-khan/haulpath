output "resource_group_name" { value = azurerm_resource_group.this.name }
output "location" { value = var.location }
output "container_app_environment_id" { value = azurerm_container_app_environment.this.id }
output "servicebus_namespace_id" { value = azurerm_servicebus_namespace.this.id }
output "servicebus_fqdn" { value = "${azurerm_servicebus_namespace.this.name}.servicebus.windows.net" }
output "key_vault_id" { value = azurerm_key_vault.this.id }
output "app_insights_secret_id" {
  description = "Versionless Key Vault secret id for the App Insights connection string"
  value       = azurerm_key_vault_secret.appi.versionless_id
}
output "app_insights_id" { value = azurerm_application_insights.this.id }
output "sql_server_fqdn" { value = azurerm_mssql_server.this.fully_qualified_domain_name }
output "sql_admin_identity_id" { value = azurerm_user_assigned_identity.sql_admin.id }
output "sql_admin_client_id" { value = azurerm_user_assigned_identity.sql_admin.client_id }

output "app_insights_connection_string" {
  value     = azurerm_application_insights.this.connection_string
  sensitive = true
}
