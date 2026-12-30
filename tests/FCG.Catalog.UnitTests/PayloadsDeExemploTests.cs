using System.Text.Json;
using FCG.Catalog.Infrastructure.Messaging;
using Xunit;

namespace FCG.Catalog.UnitTests;

public sealed class PayloadsDeExemploTests
{
    [Theory]
    [InlineData("payment-processed-approved.json", "Approved")]
    [InlineData("payment-processed-rejected.json", "Rejected")]
    public void Payloads_de_exemplo_respeitam_o_contrato(string arquivo, string status)
    {
        var json = File.ReadAllText(Path.Combine(RaizDoRepositorio(), "docs", "test-payloads", arquivo));
        var corpo = JsonSerializer.SerializeToUtf8Bytes(new
        {
            messageId = Guid.NewGuid(),
            message = JsonSerializer.Deserialize<JsonElement>(json),
            headers = new { }
        });

        var evento = AdaptadorPaymentProcessedEvent.Ler(corpo, AdaptadorPaymentProcessedEvent.ContentType);

        Assert.Equal(status, evento.Status);
    }

    private static string RaizDoRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FCG.Catalog.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");
    }
}