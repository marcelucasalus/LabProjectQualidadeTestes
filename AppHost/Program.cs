var builder = DistributedApplication.CreateBuilder(args);

// ---------------------------------------------------------------------
// Passo 2 — WireMock como recurso do AppHost.
// Sobe automaticamente junto com "aspire run" / "dotnet run", sem nenhum
// passo manual: a imagem oficial "wiremock/wiremock" carrega todos os
// mappings JSON de ../WireMockMappings assim que o container inicia.
// Um único WireMock simula as 3 dependências externas fictícias do
// Passo 1 (pagamento, notificação e consulta de dados), diferenciadas
// pelo path de cada request.
// ---------------------------------------------------------------------
var wiremock = builder.AddContainer("wiremock", "wiremock/wiremock")
    .WithBindMount("../WireMockMappings", "/home/wiremock/mappings")
    .WithHttpEndpoint(port: 8080, targetPort: 8080, name: "http");

var wiremockEndpoint = wiremock.GetEndpoint("http");

// ---------------------------------------------------------------------
// Banco SQL Server real (usado pela camada de persistência de pedidos).
// É o mesmo tipo de recurso que os 122 testes de integração do projeto
// atual esperam poder rodar localmente via TestContainers/Aspire, em vez
// de depender só da pipeline de HML (ver diagnóstico da Tarefa 09).
// ---------------------------------------------------------------------
var sql = builder.AddSqlServer("sql");
var ordersDb = sql.AddDatabase("ordersdb");

// ---------------------------------------------------------------------
// OrderApi — injeta as 3 dependências mockadas pelo WireMock e a conexão
// real com o SQL Server. WaitFor garante a ordem de subida correta,
// mantendo o "rodar tudo localmente" 100% automático.
// ---------------------------------------------------------------------
var api = builder.AddProject<Projects.OrderApi>("order-api")
    .WithReference(ordersDb)
    .WaitFor(ordersDb)
    .WaitFor(wiremock)
    .WithEnvironment("PaymentUrl", wiremockEndpoint)
    .WithEnvironment("NotificationUrl", wiremockEndpoint)
    .WithEnvironment("DataQueryUrl", wiremockEndpoint);

builder.Build().Run();
