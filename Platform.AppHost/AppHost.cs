var builder = DistributedApplication.CreateBuilder(args);

// AppHost — лише оркестрація (без бізнес-логіки): контейнери БД, сервіси, Aggregator, Gateway.
// Ім'я ресурсу (orders-api, ...) — логічне ім'я для service discovery замість localhost:port.

// --- Бази даних (Docker-контейнери з persistent volumes). Пароль SQL — параметр-секрет (user-secrets / Dashboard).
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sql = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume("platform-sql-data")
    .WithLifetime(ContainerLifetime.Persistent);
var ordersDb  = sql.AddDatabase("OrdersDb");      // Лаб. 02
var catalogDb = sql.AddDatabase("CatalogDb");     // Лаб. 03

var mongo = builder.AddMongoDB("mongo")
    .WithDataVolume("platform-mongo-data")
    .WithLifetime(ContainerLifetime.Persistent);
var reviewsDb = mongo.AddDatabase("ReviewsDb");   // Лаб. 04

// --- Мікросервіси: рядки підключення приходять як ConnectionStrings:<ім'я бази>; WaitFor — не стартувати до готовності БД
var orders = builder.AddDotnetProject("orders-api", "../Services/Orders/Orders.Api/Orders.Api.csproj")
    .WithReference(ordersDb).WaitFor(ordersDb);
var catalog = builder.AddDotnetProject("catalog-api", "../Services/Catalog/Catalog.Api/Catalog.Api.csproj")
    .WithReference(catalogDb).WaitFor(catalogDb);
var reviews = builder.AddDotnetProject("reviews-api", "../Services/Reviews/Reviews.WebApi/Reviews.WebApi.csproj")
    .WithReference(reviewsDb).WaitFor(reviewsDb);

// --- Aggregator: паралельно опитує три сервіси
var aggregator = builder.AddDotnetProject("aggregator", "../Platform.Aggregator/Platform.Aggregator.csproj")
    .WithReference(orders).WithReference(catalog).WithReference(reviews)
    .WaitFor(orders).WaitFor(catalog).WaitFor(reviews);

// --- Gateway (YARP): єдина точка входу на фіксованому порту 5000. Порядок: БД → сервіси → Aggregator → Gateway
builder.AddDotnetProject("gateway", "../Platform.ApiGateway/Platform.ApiGateway.csproj")
    .WithHttpEndpoint(port: 5000, name: "public")
    .WithReference(orders).WithReference(catalog).WithReference(reviews).WithReference(aggregator)
    .WaitFor(aggregator)
    .WithExternalHttpEndpoints();

builder.Build().Run();
