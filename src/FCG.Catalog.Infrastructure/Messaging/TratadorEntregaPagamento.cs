using FCG.Catalog.Application.Orders;
using FCG.Catalog.Application.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace FCG.Catalog.Infrastructure.Messaging;

public enum AcaoEntrega { Confirmar, Reenfileirar, EnviarParaErro }

// Tentativa: para Reenfileirar é o valor a gravar na próxima entrega (atual + 1);
// para os demais, é a tentativa atual.
public sealed record DecisaoEntrega(AcaoEntrega Acao, int Tentativa, string Detalhe, PaymentProcessedEvent? Evento)
{
    public static DecisaoEntrega Permanente(string motivo, int tentativa, PaymentProcessedEvent? evento = null) =>
        new(AcaoEntrega.EnviarParaErro, tentativa, motivo, evento);
}

public sealed class TratadorEntregaPagamento(IServiceScopeFactory scopes, ILogger logger)
{
    public const int MaxAttempts = 3;

    public async Task<DecisaoEntrega> TratarAsync(ReadOnlyMemory<byte> corpo, string? contentType,
        int tentativa, CancellationToken ct)
    {
        PaymentProcessedEvent? evento = null;
        string falha;
        var permanente = false;
        try
        {
            evento = AdaptadorPaymentProcessedEvent.Ler(corpo.Span, contentType);
            using var logScope = logger.BeginScope(new Dictionary<string, object>
            {
                ["CorrelationId"] = evento.CorrelationId, ["EventId"] = evento.EventId,
                ["PaymentId"] = evento.PaymentId, ["OrderId"] = evento.OrderId, ["Status"] = evento.Status
            });
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ContextoCorrelacao>().DefinirRecebido(evento.CorrelationId);
            var resultado = await scope.ServiceProvider.GetRequiredService<IProcessadorPagamento>()
                .ExecutarAsync(evento, ct);
            // O processador só retorna após o commit: confirmar a mensagem agora é seguro.
            return new(AcaoEntrega.Confirmar, tentativa, resultado.ToString(), evento);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PagamentoInvalidoException ex) { falha = ex.Motivo; permanente = true; }
        catch (Exception ex) { falha = ex.GetType().Name; }

        return permanente || tentativa >= MaxAttempts
            ? new(AcaoEntrega.EnviarParaErro, tentativa, falha, evento)
            : new(AcaoEntrega.Reenfileirar, tentativa + 1, falha, evento);
    }
}