var builder = DistributedApplication.CreateBuilder(args);

// Один SQL Server у контейнері; дані зберігаються у volume між запусками.
// Імена баз = імена рядків підключення в сервісах, тож код сервісів не змінюється.
var sql = builder.AddSqlServer("sql")
    .WithDataVolume("orders-sql-data")
    .WithLifetime(ContainerLifetime.Persistent);

var ordersDb = sql.AddDatabase("OrdersDb");
var catalogDb = sql.AddDatabase("CatalogDb");

// Проєкт №1 — Orders (ADO.NET + Dapper)
builder.AddDotnetProject("orders-api", "../Services/Orders/Orders.Api/Orders.Api.csproj")
    .WithReference(ordersDb)
    .WaitFor(ordersDb)
    .WithExternalHttpEndpoints();

// Проєкт №2 — Catalog (EF Core): міграції й сідінг застосовуються при старті
builder.AddDotnetProject("catalog-api", "../Services/Catalog/Catalog.Api/Catalog.Api.csproj")
    .WithReference(catalogDb)
    .WaitFor(catalogDb)
    .WithExternalHttpEndpoints();

// Проєкт №3 — Reviews (Clean Architecture + CQRS, MongoDB): індекси й сідінг при старті
var mongo = builder.AddMongoDB("mongo")
    .WithDataVolume("reviews-mongo-data")
    .WithLifetime(ContainerLifetime.Persistent);
var reviewsDb = mongo.AddDatabase("ReviewsDb");

builder.AddDotnetProject("reviews-api", "../Services/Reviews/Reviews.WebApi/Reviews.WebApi.csproj")
    .WithReference(reviewsDb)
    .WaitFor(reviewsDb)
    .WithExternalHttpEndpoints();

builder.Build().Run();
