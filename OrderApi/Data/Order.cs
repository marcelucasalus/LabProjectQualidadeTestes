namespace OrderApi.Data;

/// <summary>
/// Representa um pedido persistido no banco SQL Server real.
/// Usado pela camada de "Testes de Integração" (Passo 5): repositórios e
/// serviços isolados, validados com TestContainers contra um banco real.
/// </summary>
public class Order
{
    public int Id { get; set; }

    public string OrderId { get; set; } = default!;

    public string CustomerId { get; set; } = default!;

    public decimal Amount { get; set; }

    public string Status { get; set; } = default!;

    public DateTime CreatedAtUtc { get; set; }
}
