var builder = DistributedApplication.CreateBuilder(args);

// SQL Server у Docker-контейнері; дані зберігаються у volume між запусками.
// Ім'я бази "OrdersDb" = ім'я рядка підключення в API, тож код API не змінюється.
var sql = builder.AddSqlServer("sql")
    .WithDataVolume("orders-sql-data")
    .WithLifetime(ContainerLifetime.Persistent);

var ordersDb = sql.AddDatabase("OrdersDb");

builder.AddDotnetProject("orders-api", "../Services/Orders/Orders.Api/Orders.Api.csproj")
    .WithReference(ordersDb)
    .WaitFor(ordersDb)
    .WithExternalHttpEndpoints();

builder.Build().Run();
