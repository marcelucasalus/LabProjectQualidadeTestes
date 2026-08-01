using Microsoft.EntityFrameworkCore;

namespace OrderApi.Data;

public interface IOrderRepository
{
    Task<Order> SaveAsync(Order order, CancellationToken cancellationToken = default);

    Task<Order?> GetByOrderIdAsync(string orderId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementação real do repositório, contra o SQL Server.
/// É exatamente esta classe que a camada de "Testes de Integração"
/// (Passo 5) exercita com TestContainers, sem nenhum mock.
/// </summary>
public class OrderRepository(OrderDbContext dbContext) : IOrderRepository
{
    public async Task<Order> SaveAsync(Order order, CancellationToken cancellationToken = default)
    {
        dbContext.Orders.Add(order);
        await dbContext.SaveChangesAsync(cancellationToken);
        return order;
    }

    public Task<Order?> GetByOrderIdAsync(string orderId, CancellationToken cancellationToken = default)
        => dbContext.Orders.FirstOrDefaultAsync(o => o.OrderId == orderId, cancellationToken);
}
