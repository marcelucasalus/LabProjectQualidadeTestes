using Refit;
using System.Text.Json.Serialization;

namespace OrderApi.Clients;

// ---------------------------------------------------------------------
// Serviço externo fictício 1: Pagamento
// ---------------------------------------------------------------------
public record PaymentRequest(
    [property: JsonPropertyName("orderId")] string OrderId,
    [property: JsonPropertyName("amount")] decimal Amount);

public record PaymentResponse(
    [property: JsonPropertyName("status")] string Status);

public interface IPaymentClient
{
    [Post("/api/payments")]
    Task<PaymentResponse> ProcessPaymentAsync([Body] PaymentRequest request);
}

// ---------------------------------------------------------------------
// Serviço externo fictício 2: Notificação
// ---------------------------------------------------------------------
public record NotificationRequest(
    [property: JsonPropertyName("message")] string Message);

public interface INotificationClient
{
    [Post("/api/notifications")]
    Task SendNotificationAsync([Body] NotificationRequest request);
}

// ---------------------------------------------------------------------
// Serviço externo fictício 3: Consulta de dados (checagem de risco/fraude
// de um cliente antes de autorizar o pedido) — representa o tipo de
// dependência de "prevenção a fraude / identidade" mapeada no diagnóstico
// da Tarefa 09 (seção 3.2 do PDI).
// ---------------------------------------------------------------------
public record RiskScoreResponse(
    [property: JsonPropertyName("customerId")] string CustomerId,
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("riskLevel")] string RiskLevel);

public interface IDataQueryClient
{
    [Get("/api/customers/{customerId}/risk-score")]
    Task<RiskScoreResponse> GetRiskScoreAsync(string customerId);
}
