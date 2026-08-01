using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests;

/// <summary>
/// Fixture compartilhada: sobe a aplicacao distribuida completa (AppHost +
/// WireMock + SQL Server + OrderApi) UMA vez para toda a colecao de testes.
/// </summary>
public class OrderApiFixture : IAsyncLifetime
{
    private DistributedApplication? _app;

    public HttpClient Client { get; private set; } = default!;

    public async Task InitializeAsync()
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>();
        _app = await appHost.BuildAsync();
        await _app.StartAsync();

        // Espera o order-api (e, por consequencia via WaitFor, o SQL Server e
        // o WireMock) estarem de pe antes do primeiro request, evitando
        // testes instaveis em maquinas mais lentas.
        var resourceNotifications = _app.Services.GetRequiredService<ResourceNotificationService>();
        await resourceNotifications
            .WaitForResourceAsync("order-api", KnownResourceStates.Running)
            .WaitAsync(TimeSpan.FromSeconds(60));

        Client = _app.CreateHttpClient("order-api");
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}

[CollectionDefinition("OrderApi E2E")]
public class OrderApiCollection : ICollectionFixture<OrderApiFixture>;

/// <summary>
/// Camada 3 (Testes End-to-End) - comunicacao real entre o OrderApi e suas
/// 3 dependencias externas, orquestrada pelo .NET Aspire Testing
/// (AppHost + DistributedApplicationTestingBuilder) e simulada pelo
/// WireMock (Passo 3: sucesso, erro 500, timeout e resposta lenta).
/// Tudo roda 100% local, sem depender de pipeline (Passo 5).
/// </summary>
[Collection("OrderApi E2E")]
public class EndToEndTests(OrderApiFixture fixture)
{
    private static object Order(string orderId, string customerId, decimal amount)
        => new { orderId, customerId, amount };

    [Fact]
    public async Task CreateOrder_WithLowRiskCustomerAndNormalAmount_Should_Succeed()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-1", "cust-1", 500));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithHighRiskCustomer_Should_BeRejected()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-2", "cust-fraud-9000", 500));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenPaymentReturnsError500_Should_ReturnBadRequest()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-3", "cust-1", 5000));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenPaymentIsSlow_Should_TriggerPollyTimeoutAndReturn503()
    {
        // amount=9999 cai no stub de "resposta lenta" (delay de 5s), que
        // ultrapassa o timeout de 2s configurado via Polly no cliente de pagamento.
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-4", "cust-1", 9999));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenPaymentConnectionFails_Should_Return503()
    {
        // amount=8888 cai no stub de falha de conexao (fault), simulando um
        // timeout real de rede, nao apenas uma resposta lenta.
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-5", "cust-1", 8888));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenDataQueryReturnsError500_Should_Return503()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-6", "cust-dataquery-error", 100));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenDataQueryTimesOut_Should_Return503()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-7", "cust-dataquery-timeout", 100));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WhenDataQueryIsSlow_Should_Return503()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/orders", Order("order-8", "cust-dataquery-slow", 100));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
