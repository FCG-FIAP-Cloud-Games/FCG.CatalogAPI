# Mensageria do CatalogAPI

Transporte atual: RabbitMQ. Esta página descreve o que o Catalog publica e consome,
como o processamento é protegido e onde ficam os pontos de extensão para outro transporte.

## Mapa de publicadores e consumidores

| Papel | Classe | Mensagem | Transporte |
|---|---|---|---|
| Publicador | `RabbitMqPublisher` (acionado por `EntregadorOutbox`) | `OrderPlacedEvent` | exchange fanout `OrderPlacedEvent`, `mandatory` + publisher confirms |
| Consumidor | `PaymentProcessedConsumer` | `PaymentProcessedEvent` | fila `catalog-payment-processed`; erro em `catalog-payment-processed-error` |
| Decisão de entrega | `TratadorEntregaPagamento` | `PaymentProcessedEvent` | independente de transporte |
| Regra de negócio | `ManipuladorPaymentProcessedEvent` | `PaymentProcessedEvent` | independente de transporte |

Consumidor externo do que o Catalog publica: PaymentsAPI (fila `payments-order-placed`).
Outro consumidor do resultado de pagamento: NotificationsAPI.

## Contratos de transporte

| Evento | Corpo | Propriedades |
|---|---|---|
| `OrderPlacedEvent` | JSON puro, PascalCase | content-type `application/json`; MessageId = EventId; CorrelationId; Type = `OrderPlacedEvent` |
| `PaymentProcessedEvent` | envelope MassTransit, camelCase, evento em `message` | content-type `application/vnd.masstransit+json` |

Campos de `OrderPlacedEvent`: EventId, CorrelationId, OccurredAt, Version (=1), OrderId, UserId, GameId, Price, Currency.

Campos de `PaymentProcessedEvent`: EventId, CorrelationId, OccurredAt, Version (=1), PaymentId, OrderId,
UserId, GameId, Amount, Currency, Status (`Approved` ou `Rejected`).

## Mecanismos de confiabilidade (e onde são testados)

| Mecanismo | Implementação | Testes |
|---|---|---|
| Outbox transacional, lease de 60s com `LockToken` | `RepositorioOutbox`, `EntregadorOutbox` | `OutboxTests`, `RabbitMqOutboxTests` |
| Backoff 2/5/15/30/60s | `BackoffOutbox` | `OutboxTests` |
| Confirmação do broker (publisher confirms, `mandatory`) | `RabbitMqPublisher` | `RabbitMqOutboxTests` |
| Inbox idempotente (`ConsumerName` + `EventId`, índice `ux_inbox_consumer_event`) | `RepositorioProcessamentoPagamento` | `PaymentProcessedTests`, `PostgreSqlPaymentTests` |
| Lock por usuário/jogo | `ILockUsuarioJogo` | `PostgreSqlPaymentTests` |
| ACK somente após o commit | `PaymentProcessedConsumer` | `RabbitMqPaymentTests` (redelivery sem ACK) |
| Retry limitado a 3 tentativas e fila de erro | `TratadorEntregaPagamento` + consumer | `RabbitMqPaymentTests`, `TratadorEntregaPagamentoTests` |
| `CorrelationId` ponta a ponta | `ContextoCorrelacao` | `OutboxTests`, `PaymentProcessedTests` |

## Pontos de extensão para outro transporte

- Publicação: implementar `IPublicadorOutbox`. Falha de confirmação do broker deve lançar
  `PublicacaoNaoConfirmadaException(motivo)`, que o outbox registra em `LastError`.
- Consumo: o consumer só traduz a `DecisaoEntrega` do `TratadorEntregaPagamento`
  (`Confirmar`, `Reenfileirar`, `EnviarParaErro`) para as operações do broker.