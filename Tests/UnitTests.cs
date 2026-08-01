using Moq;
using OrderApi;
using OrderApi.Clients;
using OrderApi.Data;
using Xunit;

namespace Tests;

/// <summary>
/// Camada 1 (Testes Unitários) — regras de negócio do <see cref="OrderService"/>
/// isoladas via mocks / C# puro. Sem HTTP, sem banco, sem containers:
/// roda em milissegundos e 100% local, exatamente como pede o Passo 5.
/// </summary>
public class OrderServiceTests
{
    private static OrderService CreateService(
        Mock<IDataQueryClient> dataQuery,
        Mock<IPaymentClient> payment,
        Mock<INotificationClient> notification,
        Mock<IOrderRepository> repository)
        => new(dataQuery.Object, payment.Object, notification.Object, repository.Object);

    [Fact]
    public async Task ProcessOrderAsync_Should_ApproveOrder_When_RiskIsLowAndPaymentApproved()
    {
        // Arrange
        var dataQuery = new Mock<IDataQueryClient>();
        dataQuery.Setup(c => c.GetRiskScoreAsync(It.IsAny<string>()))
            .ReturnsAsync(new RiskScoreResponse("cust-1", 10, "low"));

        var payment = new Mock<IPaymentClient>();
        payment.Setup(p => p.ProcessPaymentAsync(It.IsAny<PaymentRequest>()))
            .ReturnsAsync(new PaymentResponse("approved"));

        var notification = new Mock<INotificationClient>();
        var repository = new Mock<IOrderRepository>();
        repository.Setup(r => r.SaveAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Order order, CancellationToken _) => order);

        var service = CreateService(dataQuery, payment, notification, repository);

        // Act
        var result = await service.ProcessOrderAsync(new OrderRequest("123", "cust-1", 100m));

        // Assert
        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        payment.Verify(p => p.ProcessPaymentAsync(It.IsAny<PaymentRequest>()), Times.Once);
        repository.Verify(r => r.SaveAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Once);
        notification.Verify(n => n.SendNotificationAsync(It.IsAny<NotificationRequest>()), Times.Once);
    }

    [Fact]
    public async Task ProcessOrderAsync_Should_RejectOrder_When_CustomerIsHighRisk()
    {
        // Arrange
        var dataQuery = new Mock<IDataQueryClient>();
        dataQuery.Setup(c => c.GetRiskScoreAsync(It.IsAny<string>()))
            .ReturnsAsync(new RiskScoreResponse("cust-fraud", 95, "high"));

        var payment = new Mock<IPaymentClient>();
        var notification = new Mock<INotificationClient>();
        var repository = new Mock<IOrderRepository>();

        var service = CreateService(dataQuery, payment, notification, repository);

        // Act
        var result = await service.ProcessOrderAsync(new OrderRequest("456", "cust-fraud", 999999m));

        // Assert: pedido é rejeitado ANTES de qualquer cobrança/persistência.
        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        payment.Verify(p => p.ProcessPaymentAsync(It.IsAny<PaymentRequest>()), Times.Never);
        repository.Verify(r => r.SaveAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
        notification.Verify(n => n.SendNotificationAsync(It.IsAny<NotificationRequest>()), Times.Never);
    }

    [Fact]
    public async Task ProcessOrderAsync_Should_RejectOrder_When_PaymentIsNotApproved()
    {
        // Arrange
        var dataQuery = new Mock<IDataQueryClient>();
        dataQuery.Setup(c => c.GetRiskScoreAsync(It.IsAny<string>()))
            .ReturnsAsync(new RiskScoreResponse("cust-2", 20, "low"));

        var payment = new Mock<IPaymentClient>();
        payment.Setup(p => p.ProcessPaymentAsync(It.IsAny<PaymentRequest>()))
            .ReturnsAsync(new PaymentResponse("declined"));

        var notification = new Mock<INotificationClient>();
        var repository = new Mock<IOrderRepository>();

        var service = CreateService(dataQuery, payment, notification, repository);

        // Act
        var result = await service.ProcessOrderAsync(new OrderRequest("789", "cust-2", 5000m));

        // Assert
        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
        repository.Verify(r => r.SaveAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
        notification.Verify(n => n.SendNotificationAsync(It.IsAny<NotificationRequest>()), Times.Never);
    }

    [Fact]
    public async Task ProcessOrderAsync_Should_AcceptOrder_When_PaymentIsApprovedButLate()
    {
        // Arrange
        var dataQuery = new Mock<IDataQueryClient>();
        dataQuery.Setup(c => c.GetRiskScoreAsync(It.IsAny<string>()))
            .ReturnsAsync(new RiskScoreResponse("cust-3", 15, "low"));

        var payment = new Mock<IPaymentClient>();
        payment.Setup(p => p.ProcessPaymentAsync(It.IsAny<PaymentRequest>()))
            .ReturnsAsync(new PaymentResponse("approved_but_late"));

        var notification = new Mock<INotificationClient>();
        var repository = new Mock<IOrderRepository>();
        repository.Setup(r => r.SaveAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Order order, CancellationToken _) => order);

        var service = CreateService(dataQuery, payment, notification, repository);

        // Act
        var result = await service.ProcessOrderAsync(new OrderRequest("999", "cust-3", 9999m));

        // Assert
        Assert.True(result.Success);
        Assert.Equal("approved_but_late", result.Status);
    }
}
