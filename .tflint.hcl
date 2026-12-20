plugin "terraform" {
  enabled = true
  preset  = "recommended"
}
plugin "azurerm" {
  enabled = true
  version = "0.30.0"
  source  = "github.com/terraform-linters/tflint-ruleset-azurerm"
}

# The dev environment must be fully destroyable (`terraform destroy` after every demo,
# zero standing cost). A production env would turn this back on.
rule "azurerm_resources_missing_prevent_destroy" {
  enabled = false
}
