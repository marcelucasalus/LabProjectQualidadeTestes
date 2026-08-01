using Microsoft.Extensions.Http.Resilience;
using OrderApi;
using OrderApi.Clients;
using OrderApi.Data;
using Microsoft.OpenApi.Models;
using Polly;
using Refit;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------
// Documentação da API (OpenAPI/Swagger) — gera o documento OpenAPI a
// partir dos endpoints minimal API e expõe uma UI interativa para
// explorar e testar o único endpoint público do serviço (POST /api/orders).
// ---------------------------------------------------------------------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Order API",
        Version = "v1",
        Description = "API de laboratório que orquestra checagem de risco, pagamento, " +
                      "persistência e notificação de um pedido, usando Refit para os " +
                      "clientes HTTP e WireMock para simular os serviços externos."
    });
});

// URLs dos 3 serviços externos fictícios, todos apontando para o WireMock
// registrado no AppHost (Passo 2), diferenciados por path.
var paymentUrl = builder.Configuration["PaymentUrl"] ?? "http://localhost:8080";
var notificationUrl = builder.Configuration["NotificationUrl"] ?? "http://localhost:8080";
var dataQueryUrl = builder.Configuration["DataQueryUrl"] ?? "http://localhost:8080";

// ---------------------------------------------------------------------
// Passo 4 — Retry com backoff + timeout (Polly) em cada cliente Refit,
// validados contra os stubs de falha (erro 500, timeout, resposta lenta)
// criados no WireMock (Passo 3).
// ---------------------------------------------------------------------

// Consulta de dados: é a primeira chamada do fluxo (checagem de risco),
// então falhar rápido é importante para não atrasar o pedido à toa.
builder.Services.AddRefitClient<IDataQueryClient>()
    .ConfigureHttpClient(c => c.BaseAddress = new Uri(dataQueryUrl))
    .AddResilienceHandler("DataQueryResilience", b =>
    {
        b.AddTimeout(TimeSpan.FromSeconds(2));
        b.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(300),
            BackoffType = DelayBackoffType.Exponential
        });
    });

// Pagamento: timeout de 2s + até 3 retries com backoff exponencial.
builder.Services.AddRefitClient<IPaymentClient>()
    .ConfigureHttpClient(c => c.BaseAddress = new Uri(paymentUrl))
    .AddResilienceHandler("PaymentResilience", b =>
    {
        b.AddTimeout(TimeSpan.FromSeconds(2));
        b.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(500),
            BackoffType = DelayBackoffType.Exponential
        });
    });

// Notificação: usa o handler padrão do Microsoft.Extensions.Http.Resilience
// (retry + circuit breaker + timeout), pois uma falha aqui é tolerável e
// não deveria travar o restante do pedido com uma política tão agressiva.
builder.Services.AddRefitClient<INotificationClient>()
    .ConfigureHttpClient(c => c.BaseAddress = new Uri(notificationUrl))
    .AddStandardResilienceHandler();

// ---------------------------------------------------------------------
// Passo 5 (camada de integração) — persistência real em SQL Server.
// ---------------------------------------------------------------------
builder.AddSqlServerDbContext<OrderDbContext>("ordersdb");
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<OrderService>();

var app = builder.Build();

// Swagger/OpenAPI: JSON em /swagger/v1/swagger.json e UI interativa em /swagger.
// Habilitado só em Development (padrão do "dotnet run" / "aspire run" local);
// para expor em outros ambientes, remova o if abaixo.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Order API v1");
    });
}

// Cria o schema automaticamente ao subir localmente (projeto de laboratório:
// sem pipeline de migrations dedicada).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapPost("/api/orders", async (OrderRequest req, OrderService orderService) =>
{
    try
    {
        var result = await orderService.ProcessOrderAsync(req);
        return result.StatusCode == 200
            ? Results.Ok(new { result.Message, result.Status })
            : Results.BadRequest(new { result.Message, result.Status });
    }
    catch (Exception ex)
    {
        // 503 quando há timeout/erro de resiliência do Polly (payment ou
        // data-query) ou qualquer outra falha inesperada no fluxo.
        return Results.Problem(detail: ex.Message, statusCode: 503);
    }
});

app.Run();
