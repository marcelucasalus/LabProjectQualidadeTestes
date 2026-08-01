using Microsoft.EntityFrameworkCore;
using OrderApi.Data;
using Testcontainers.MsSql;
using Xunit;

namespace Tests;

/// <summary>
/// Fixture compartilhada entre os testes da coleção: sobe UM único
/// container SQL Server real (via TestContainers) para toda a classe de
/// testes, em vez de um container por teste.
/// </summary>
public class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public OrderDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseSqlServer(_container.GetConnectionString())
            .Options;

        return new OrderDbContext(options);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var db = CreateDbContext();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition("SqlServer Integration")]
public class SqlServerCollection : ICollectionFixture<SqlServerFixture>;

/// <summary>
/// Camada 2 (Testes de Integração) — <see cref="OrderRepository"/> validado
/// contra um banco SQL Server real rodando em container, via TestContainers.
/// Nenhum mock aqui: é exatamente o comportamento real de persistência.
/// </summary>
[Collection("SqlServer Integration")]
public class OrderRepositoryIntegrationTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task SaveAsync_Should_PersistOrder_InRealSqlServer()
    {
        // Arrange
        await using var db = fixture.CreateDbContext();
        var repository = new OrderRepository(db);

        var order = new Order
        {
            OrderId = Guid.NewGuid().ToString(),
            CustomerId = "cust-1",
            Amount = 150m,
            Status = "approved",
            CreatedAtUtc = DateTime.UtcNow
        };

        // Act
        var saved = await repository.SaveAsync(order);

        // Assert
        Assert.True(saved.Id > 0);
    }

    [Fact]
    public async Task GetByOrderIdAsync_Should_ReturnPersistedOrder()
    {
        // Arrange
        await using var db = fixture.CreateDbContext();
        var repository = new OrderRepository(db);
        var orderId = Guid.NewGuid().ToString();

        await repository.SaveAsync(new Order
        {
            OrderId = orderId,
            CustomerId = "cust-2",
            Amount = 99.90m,
            Status = "approved",
            CreatedAtUtc = DateTime.UtcNow
        });

        // Act
        var found = await repository.GetByOrderIdAsync(orderId);

        // Assert
        Assert.NotNull(found);
        Assert.Equal("cust-2", found!.CustomerId);
        Assert.Equal(99.90m, found.Amount);
    }

    [Fact]
    public async Task GetByOrderIdAsync_Should_ReturnNull_WhenOrderDoesNotExist()
    {
        // Arrange
        await using var db = fixture.CreateDbContext();
        var repository = new OrderRepository(db);

        // Act
        var found = await repository.GetByOrderIdAsync($"does-not-exist-{Guid.NewGuid()}");

        // Assert
        Assert.Null(found);
    }
}
