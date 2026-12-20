output "url" {
  value = try("https://${azurerm_container_app.this.ingress[0].fqdn}", null)
}
output "identity_principal_id" { value = azurerm_user_assigned_identity.this.principal_id }
output "identity_client_id" { value = azurerm_user_assigned_identity.this.client_id }
