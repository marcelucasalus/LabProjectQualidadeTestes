using OrderApi.Clients;
using OrderApi.Data;

namespace OrderApi;

public record OrderRequest(string OrderId, string CustomerId, decimal Amount);

public record OrderResult(bool Success, string Message, string? Status, int StatusCode);

/// <summary>
/// Orquestra o fluxo de um pedido: consulta de risco -> pagamento ->
/// persistência -> notificação.
/// Fica de propósito isolada do endpoint HTTP (Program.cs) para poder ser
/// testada como "Teste Unitário" (Passo 5, camada 1): regras de negócio
/// isoladas via mocks / C# puro, sem nenhuma dependência externa real.
/// </summary>
public class OrderService(
    IDataQueryClient dataQueryClient,
    IPaymentClient paymentClient,
    INotificationClient notificationClient,
    IOrderRepository orderRepository)
{
    public async Task<OrderResult> ProcessOrderAsync(OrderRequest request, CancellationToken cancellationToken = default)
    {
        // Regra de negócio: pedidos de clientes classificados como alto risco
        // são rejeitados antes de qualquer cobrança.
        var risk = await dataQueryClient.GetRiskScoreAsync(request.CustomerId);
        if (risk.RiskLevel == "high")
        {
            return new OrderResult(false, "Order rejected by risk check.", risk.RiskLevel, StatusCode: 400);
        }

        var paymentResponse = await paymentClient.ProcessPaymentAsync(new PaymentRequest(request.OrderId, request.Amount));
        if (paymentResponse.Status is not ("approved" or "approved_but_late"))
        {
            return new OrderResult(false, "Payment not approved.", paymentResponse.Status, StatusCode: 400);
        }

        await orderRepository.SaveAsync(new Order
        {
            OrderId = request.OrderId,
            CustomerId = request.CustomerId,
            Amount = request.Amount,
            Status = paymentResponse.Status,
            CreatedAtUtc = DateTime.UtcNow
        }, cancellationToken);

        await notificationClient.SendNotificationAsync(new NotificationRequest($"Order {request.OrderId} approved."));

        return new OrderResult(true, "Order processed successfully.", paymentResponse.Status, StatusCode: 200);
    }
}
