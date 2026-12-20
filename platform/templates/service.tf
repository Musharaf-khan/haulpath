# __NAME__ — scaffolded by platform/new-service. Gets its own managed identity,
# Key Vault read access and a Container App on the shared platform.
module "__TFNAME__" {
  source       = "../../../platform/terraform/modules/service"
  name         = "__NAME__"
  platform     = module.platform
  image        = "${var.image_repo}/__NAME__:${var.image_tag}"
  ingress_port = 8080
}

output "__TFNAME___url" { value = module.__TFNAME__.url }
