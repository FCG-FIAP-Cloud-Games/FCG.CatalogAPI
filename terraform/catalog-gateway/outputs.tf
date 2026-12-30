output "public_base_path" {
  description = "Prefixo público para acessar os endpoints do Catalog."
  value       = "/${var.api_mapping_key}"
}

output "route_keys" {
  description = "Rotas registradas na HTTP API."
  value       = sort(tolist(local.routes))
}
