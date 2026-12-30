using System.Text.Json;
using FCG.Catalog.Application.Orders;
using FCG.Catalog.Application.Payments;
using FCG.Catalog.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FCG.Catalog.UnitTests;

public sealed class TratadorEntregaPagamentoTests
{
    private const string ContentType = AdaptadorPaymentProcessedEvent.ContentType;

    private sealed class Estado
    {
        public int Chamadas;
        public Guid? Correlacao;
        public Func<Task<ResultadoPagamento>> Comportamento = () => Task.FromResult(ResultadoPagamento.Processado);
    }

    private sealed class Processador(ContextoCorrelacao contexto, Estado estado) : IProcessadorPagamento
    {
        public Task<ResultadoPagamento> ExecutarAsync(PaymentProcessedEvent evento, CancellationToken ct)
        {
            estado.Chamadas++;
            estado.Correlacao = contexto.CorrelationId;
            return estado.Comportamento();
        }
    }

    private static (TratadorEntregaPagamento Tratador, Estado Estado) Criar()
    {
        var estado = new Estado();
        var services = new ServiceCollection();
        services.AddScoped<ContextoCorrelacao>();
        services.AddScoped<IProcessadorPagamento>(sp =>
            new Processador(sp.GetRequiredService<ContextoCorrelacao>(), estado));
        var provider = services.BuildServiceProvider();
        return (new TratadorEntregaPagamento(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger.Instance), estado);
    }

    private static PaymentProcessedEvent Evento(string status = "Approved") => new()
    {
        EventId = Guid.NewGuid(), CorrelationId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
        Version = 1, PaymentId = Guid.NewGuid(), OrderId = Guid.NewGuid(), UserId = Guid.NewGuid(),
        GameId = Guid.NewGuid(), Amount = 59.90m, Currency = "BRL", Status = status
    };

    private static byte[] Corpo(PaymentProcessedEvent e) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        messageId = Guid.NewGuid(), correlationId = e.CorrelationId,
        messageType = new[] { "urn:message:FCG.Payments.Application.Messaging:PaymentProcessedEvent" },
        message = e, headers = new { }
    }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Theory]
    [InlineData(ResultadoPagamento.Processado)]
    [InlineData(ResultadoPagamento.Duplicado)]
    [InlineData(ResultadoPagamento.Compativel)]
    public async Task Sucesso_confirma_com_o_resultado_do_processador(ResultadoPagamento resultado)
    {
        var (tratador, estado) = Criar();
        estado.Comportamento = () => Task.FromResult(resultado);
        var e = Evento();

        var decisao = await tratador.TratarAsync(Corpo(e), ContentType, 1, CancellationToken.None);

        Assert.Equal(AcaoEntrega.Confirmar, decisao.Acao);
        Assert.Equal(resultado.ToString(), decisao.Detalhe);
        Assert.Equal(e.EventId, decisao.Evento!.EventId);
    }

    [Fact]
    public async Task Correlacao_do_evento_e_definida_no_escopo_do_processador()
    {
        var (tratador, estado) = Criar();
        var e = Evento();
        await tratador.TratarAsync(Corpo(e), ContentType, 1, CancellationToken.None);
        Assert.Equal(e.CorrelationId, estado.Correlacao);
    }

    [Fact]
    public async Task Invalido_do_processador_e_permanente_e_mantem_a_tentativa()
    {
        var (tratador, estado) = Criar();
        estado.Comportamento = () => throw new PagamentoInvalidoException("ResultadoContraditorio");

        var decisao = await tratador.TratarAsync(Corpo(Evento()), ContentType, 2, CancellationToken.None);

        Assert.Equal(AcaoEntrega.EnviarParaErro, decisao.Acao);
        Assert.Equal(2, decisao.Tentativa);
        Assert.Equal("ResultadoContraditorio", decisao.Detalhe);
    }

    [Theory]
    [InlineData("{", ContentType)]
    [InlineData("{\"message\":null}", ContentType)]
    [InlineData("{}", "application/json")]
    public async Task Corpo_ou_content_type_invalido_vai_para_erro_sem_chamar_o_processador(string corpo, string tipo)
    {
        var (tratador, estado) = Criar();

        var decisao = await tratador.TratarAsync(System.Text.Encoding.UTF8.GetBytes(corpo), tipo, 1,
            CancellationToken.None);

        Assert.Equal(AcaoEntrega.EnviarParaErro, decisao.Acao);
        Assert.Equal(0, estado.Chamadas);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task Falha_transitoria_reenfileira_com_a_proxima_tentativa(int atual, int esperada)
    {
        var (tratador, estado) = Criar();
        estado.Comportamento = () => throw new TimeoutException();

        var decisao = await tratador.TratarAsync(Corpo(Evento()), ContentType, atual, CancellationToken.None);

        Assert.Equal(AcaoEntrega.Reenfileirar, decisao.Acao);
        Assert.Equal(esperada, decisao.Tentativa);
        Assert.Equal(nameof(TimeoutException), decisao.Detalhe);
    }

    [Fact]
    public async Task Falha_transitoria_na_ultima_tentativa_vai_para_erro()
    {
        var (tratador, estado) = Criar();
        estado.Comportamento = () => throw new TimeoutException();

        var decisao = await tratador.TratarAsync(Corpo(Evento()), ContentType,
            TratadorEntregaPagamento.MaxAttempts, CancellationToken.None);

        Assert.Equal(AcaoEntrega.EnviarParaErro, decisao.Acao);
        Assert.Equal(TratadorEntregaPagamento.MaxAttempts, decisao.Tentativa);
    }

    [Fact]
    public async Task Cancelamento_propaga_e_nao_vira_decisao()
    {
        var (tratador, estado) = Criar();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        estado.Comportamento = () => Task.FromException<ResultadoPagamento>(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            tratador.TratarAsync(Corpo(Evento()), ContentType, 1, cts.Token));
    }
}