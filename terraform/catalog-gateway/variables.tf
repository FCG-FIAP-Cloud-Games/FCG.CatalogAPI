variable "api_id" {
  description = "ID da HTTP API Gateway compartilhada existente."
  type        = string
}

variable "stage_id" {
  description = "ID do stage existente da HTTP API (atributo id do recurso aws_apigatewayv2_stage)."
  type        = string
}

variable "domain_name" {
  description = "Nome do domínio customizado associado à HTTP API."
  type        = string
}

variable "vpc_link_id" {
  description = "ID do VPC Link usado para alcançar o ALB privado do Catalog."
  type        = string
}

variable "integration_uri" {
  description = "ARN do listener HTTP/HTTPS do ALB que encaminha para a CatalogAPI."
  type        = string
}

variable "api_mapping_key" {
  description = "Prefixo público do mapeamento do domínio para esta API."
  type        = string
  default     = "catalog"

  validation {
    condition     = length(var.api_mapping_key) > 0 && !strcontains(var.api_mapping_key, "/")
    error_message = "api_mapping_key deve ser um segmento não vazio, sem barras."
  }
}
