param(
  [Parameter(Mandatory)][ValidateSet('Approved','Rejected')][string]$Status,
  [Parameter(Mandatory)][guid]$OrderId, [Parameter(Mandatory)][guid]$UserId,
  [Parameter(Mandatory)][guid]$GameId, [Parameter(Mandatory)][decimal]$Amount,
  [string]$Currency = 'BRL', [guid]$EventId = [guid]::NewGuid(),
  [string]$ApiUrl = 'http://localhost:15672/api',
  [string]$Exchange = 'PaymentProcessedEvent', [string]$VHost = '/')
$ErrorActionPreference = 'Stop'
if (!$env:RABBITMQ_USER -or !$env:RABBITMQ_PASSWORD) { throw 'Defina RABBITMQ_USER e RABBITMQ_PASSWORD.' }
$correlationId = [guid]::NewGuid().ToString()
$message = [ordered]@{
  eventId = $EventId.ToString(); correlationId = $correlationId
  occurredAt = (Get-Date).ToUniversalTime().ToString('o'); version = 1
  paymentId = [guid]::NewGuid().ToString(); orderId = $OrderId.ToString()
  userId = $UserId.ToString(); gameId = $GameId.ToString()
  amount = $Amount; currency = $Currency; status = $Status }
$envelope = [ordered]@{
  messageId = $EventId.ToString(); correlationId = $correlationId
  messageType = @('urn:message:FCG.Notifications.Application.Messaging.Contracts:PaymentProcessedEvent')
  message = $message; headers = @{} }
$body = [ordered]@{
  properties = [ordered]@{ delivery_mode = 2; content_type = 'application/vnd.masstransit+json'
                           message_id = $EventId.ToString() }
  routing_key = ''; payload = ($envelope | ConvertTo-Json -Depth 6 -Compress)
  payload_encoding = 'string' } | ConvertTo-Json -Depth 6 -Compress
$pair = "$($env:RABBITMQ_USER):$($env:RABBITMQ_PASSWORD)"
$headers = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pair)) }
$url = "$ApiUrl/exchanges/$([uri]::EscapeDataString($VHost))/$([uri]::EscapeDataString($Exchange))/publish"
$r = Invoke-RestMethod -Method Post -Uri $url -Headers $headers -ContentType 'application/json' -Body $body
if (-not $r.routed) { throw "Evento NÃO roteado: nenhuma fila ligada a '$Exchange'." }
Write-Host "Publicado $Status EventId=$EventId OrderId=$OrderId"