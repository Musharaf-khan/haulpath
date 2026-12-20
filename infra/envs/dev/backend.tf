# Remote state in Azure Storage. The blob lease gives state locking: a second
# plan/apply waits or fails instead of corrupting state.
# Values come from `terraform init -backend-config=backend.hcl` (see README).
terraform {
  backend "azurerm" {
    use_azuread_auth = true # Entra auth to the state blob; OIDC vs az CLI comes from ARM_USE_OIDC
    key              = "haulpath-dev.tfstate"
  }
}
