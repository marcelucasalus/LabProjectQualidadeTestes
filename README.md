# Laboratório — Débito Técnico, WireMock, TestContainers e .NET Aspire

Projeto pessoal de laboratório referente as **Tarefas do PDI** (bloco "Testes de
Integração e Qualidade"). Implementa, na prática, os 5 passos do plano de
implementação da "Trilho 1" descrito no documento da tarefa.

Stack: **.NET 10**, **.NET Aspire 13**, **Refit**, **Microsoft.Extensions.Http.Resilience
(Polly)**, **WireMock**, **TestContainers**, **EF Core + SQL Server**, **xUnit** e **Moq**.

## Estrutura do projeto

```
AppHost/            Orquestrador Aspire (Passo 2)
OrderApi/            API com os 3 clientes externos + persistência
  Clients.cs         Payment, Notification e DataQuery (Refit) — Passo 1
  OrderService.cs     Regra de negócio isolada do endpoint HTTP
  Data/               DbContext, entidade e repositório (SQL Server real)
  Program.cs          Wiring de DI + resiliência (Polly) — Passo 4
Tests/
  UnitTests.cs         Camada 1 — regras de negócio via Moq (C# puro)
  IntegrationTests.cs  Camada 2 — repositório vs. SQL Server real (TestContainers)
  E2ETests.cs          Camada 3 — fluxo completo via Aspire Testing + WireMock
WireMockMappings/    Stubs de sucesso, erro 500, timeout e resposta lenta — Passo 3
```

## Passo 1 — Serviços externos fictícios

Três dependências externas simuladas, representando o tipo de dependência
mapeado no diagnóstico da Tarefa 09 (seção 3.2 do PDI):

| Cliente             | Papel no fluxo                                             |
|---------------------|--------------------------------------------------------------|
| `IPaymentClient`     | Processa o pagamento do pedido                              |
| `INotificationClient`| Notifica o cliente após o pedido ser aprovado                |
| `IDataQueryClient`   | Consulta de risco/fraude do cliente, antes de cobrar         |

O fluxo de um pedido (`OrderService.ProcessOrderAsync`) é: **consulta de
risco → pagamento → persistência → notificação**. Um cliente classificado
como alto risco é rejeitado antes de qualquer cobrança.

## Passo 2 — WireMock no AppHost

Em `AppHost/Program.cs`, o WireMock é registrado como um recurso de
container (`builder.AddContainer("wiremock", "wiremock/wiremock")`), com
bind mount para a pasta `WireMockMappings/`. A imagem oficial do WireMock
carrega todos os arquivos JSON dessa pasta automaticamente ao iniciar —
**nenhum passo manual** é necessário. Um único WireMock atende às 3
dependências, diferenciadas por path (`/api/payments`, `/api/notifications`,
`/api/customers/{id}/risk-score`).

O AppHost também registra um recurso SQL Server real (`Aspire.Hosting.SqlServer`),
usado pela camada de persistência.

## Passo 3 — Stubs de sucesso e de falha

Para as duas dependências "de bloqueio" do fluxo (pagamento e consulta de
dados), existem 4 cenários cada, selecionados por `amount` (pagamento) ou
por `customerId` (consulta de dados):

| Cenário           | Pagamento (`amount`) | Consulta de dados (`customerId`)     |
|-------------------|-----------------------|----------------------------------------|
| Sucesso           | `< 1000`              | qualquer, exceto os especiais abaixo   |
| Erro 500          | `5000`                | `cust-dataquery-error`                 |
| Timeout real (fault)| `8888`              | `cust-dataquery-timeout`               |
| Resposta lenta    | `9999`                | `cust-dataquery-slow`                  |
| Alto risco (regra de negócio) | —          | `cust-fraud-9000`                      |

"Timeout real" usa o campo `"fault": "CONNECTION_RESET_BY_PEER"` do WireMock
(conexão derrubada), diferente de "resposta lenta", que responde `200` após
um `fixedDelayMilliseconds` de 5s — suficiente para violar o timeout de 2s
configurado no cliente e demonstrar o comportamento do Polly nesse caso.

## Passo 4 — Retry e timeout com Polly

Em `OrderApi/Program.cs`, cada cliente Refit tem sua própria política de
resiliência via `Microsoft.Extensions.Http.Resilience`:

- **Consulta de dados** e **Pagamento**: timeout de 2s + até 3 retries com
  backoff exponencial (`AddResilienceHandler`), validados diretamente contra
  os stubs de falha do Passo 3.
- **Notificação**: usa o `AddStandardResilienceHandler()` padrão (retry +
  circuit breaker + timeout), por ser uma falha tolerável no fluxo.

## Passo 5 — As 3 camadas de teste

| Camada        | Arquivo                  | Ferramenta                                   | O que valida                         |
|---------------|---------------------------|-----------------------------------------------|----------------------------------------|
| Unitário      | `Tests/UnitTests.cs`      | xUnit + Moq                                   | Regras de negócio do `OrderService`, sem nenhuma dependência externa |
| Integração    | `Tests/IntegrationTests.cs`| TestContainers (SQL Server real)             | `OrderRepository` persistindo/lendo dados reais |
| End-to-end    | `Tests/E2ETests.cs`       | .NET Aspire Testing + WireMock                | Fluxo completo do pedido, incluindo retry/timeout reais contra os stubs |

Todas as camadas rodam **100% localmente**, sem depender de nenhuma pipeline.

## Como rodar

Pré-requisitos: **.NET 10 SDK** e **Docker** (ou outro engine de containers
compatível) em execução — é usado tanto pelo WireMock e SQL Server do AppHost
quanto pelo TestContainers dos testes de integração.

```bash
# Subir a aplicação completa localmente (API + WireMock + SQL Server)
cd AppHost
dotnet run
# ou, com a CLI do Aspire instalada:
aspire run
```

```bash
# Rodar todos os testes
dotnet test

# Rodar só uma camada específica
dotnet test --filter FullyQualifiedName~OrderServiceTests            # unitários
dotnet test --filter FullyQualifiedName~OrderRepositoryIntegrationTests # integração
dotnet test --filter FullyQualifiedName~EndToEndTests                 # end-to-end
```

## Próximos passos (Trilho 2 — projeto atual)

Com o padrão validado neste laboratório, o passo seguinte é replicar a
mesma estrutura no projeto atual (ver seção 5.2 do documento da Tarefa 09):
priorizar as dependências mais usadas pelos 122 testes de integração,
completar o registro do WireMock no Aspire já existente, migrar um grupo
piloto de testes e medir o ganho real de tempo de feedback antes de expandir
para o restante da suíte.
