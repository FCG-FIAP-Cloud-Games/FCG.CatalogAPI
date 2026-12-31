locals {
  routes = toset([
    "GET /api/v1/jogos",
    "POST /api/v1/jogos",
    "GET /api/v1/jogos/{id}",
    "PUT /api/v1/jogos/{id}",
    "POST /api/v1/pedidos",
    "GET /api/v1/pedidos/{id}",
    "GET /api/v1/biblioteca",
  ])
}

resource "aws_apigatewayv2_integration" "catalog" {
  api_id                 = var.api_id
  integration_type       = "HTTP_PROXY"
  integration_method     = "ANY"
  integration_uri        = var.integration_uri
  connection_type        = "VPC_LINK"
  connection_id          = var.vpc_link_id
  payload_format_version = "1.0"
  timeout_milliseconds   = 30000
}

resource "aws_apigatewayv2_route" "catalog" {
  for_each = local.routes

  api_id             = var.api_id
  route_key          = each.value
  target             = "integrations/${aws_apigatewayv2_integration.catalog.id}"
  authorization_type = "NONE"
}

resource "aws_apigatewayv2_api_mapping" "catalog" {
  api_id          = var.api_id
  domain_name     = var.domain_name
  stage           = var.stage_id
  api_mapping_key = var.api_mapping_key
}
