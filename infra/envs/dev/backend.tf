# Remote state in Azure Storage. The blob lease gives state locking: a second
# plan/apply waits or fails instead of corrupting state.
# Values come from `terraform init -backend-config=backend.hcl` (see README).
terraform {
  backend "azurerm" {
    use_oidc         = true
    use_azuread_auth = true
    key              = "haulpath-dev.tfstate"
  }
}
