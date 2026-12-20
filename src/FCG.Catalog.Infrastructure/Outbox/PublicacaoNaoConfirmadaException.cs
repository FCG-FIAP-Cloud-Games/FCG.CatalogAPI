namespace FCG.Catalog.Infrastructure.Outbox;

// Falha de confirmação do broker, independente do transporte.
// Motivo é um código estável, sem dados sensíveis.
public sealed class PublicacaoNaoConfirmadaException(string motivo) : Exception(motivo)
{
    public string Motivo { get; } = motivo;
}