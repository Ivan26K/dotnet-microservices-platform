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
var identityDb = sql.AddDatabase("IdentityDb");   // Лаб. 09

var mongo = builder.AddMongoDB("mongo")
    .WithDataVolume("platform-mongo-data")
    .WithLifetime(ContainerLifetime.Persistent);
var reviewsDb = mongo.AddDatabase("ReviewsDb");   // Лаб. 04

// --- Redis (Лаб. 06): L2-кеш Каталогу та кеш агрегованих відповідей; ConnectionStrings:redis передається через WithReference
var redis = builder.AddRedis("redis")
    .WithDataVolume("platform-redis-data")
    .WithLifetime(ContainerLifetime.Persistent);

// --- RabbitMQ (Лаб. 08): брокер подій Каталогу; Management UI на порту 15672
var rabbit = builder.AddRabbitMQ("rabbitmq")
    .WithDataVolume("platform-rabbitmq-data")
    .WithManagementPlugin()
    .WithLifetime(ContainerLifetime.Persistent);

// --- Лаб. 09: секрети JWT і пароля адміністратора — параметри AppHost (user-secrets), не в коді
var jwtSecret = builder.AddParameter("jwt-secret", secret: true);
var adminPassword = builder.AddParameter("admin-password", secret: true);

var auth = builder.AddDotnetProject("auth-api", "../Services/Auth/Auth.Api/Auth.Api.csproj")
    .WithReference(identityDb).WaitFor(identityDb)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("Auth__AdminPassword", adminPassword)
    .WithHttpHealthCheck("/health");

// --- Мікросервіси: рядки підключення приходять як ConnectionStrings:<ім'я бази>; WaitFor — не стартувати до готовності БД
var orders = builder.AddDotnetProject("orders-api", "../Services/Orders/Orders.Api/Orders.Api.csproj")
    .WithReference(ordersDb).WaitFor(ordersDb)
    .WithHttpEndpoint(name: "grpc", env: "GRPC_PORT")                     // окремий HTTP/2-порт для gRPC (Лаб. 06)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithHttpHealthCheck("/health");                                      // стан у Dashboard; WaitFor чекає Healthy (Лаб. 07)
var catalog = builder.AddDotnetProject("catalog-api", "../Services/Catalog/Catalog.Api/Catalog.Api.csproj")
    .WithReference(catalogDb).WaitFor(catalogDb)
    .WithReference(redis).WaitFor(redis)
    .WithHttpEndpoint(name: "grpc", env: "GRPC_PORT")
    .WithReference(rabbit).WaitFor(rabbit)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithHttpHealthCheck("/health");                                     // стан у Dashboard; WaitFor чекає Healthy (Лаб. 07)
var reviews = builder.AddDotnetProject("reviews-api", "../Services/Reviews/Reviews.WebApi/Reviews.WebApi.csproj")
    .WithReference(reviewsDb).WaitFor(reviewsDb)
    .WithHttpEndpoint(name: "grpc", env: "GRPC_PORT")
    .WithReference(rabbit).WaitFor(rabbit)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithHttpHealthCheck("/health");                                     // стан у Dashboard; WaitFor чекає Healthy (Лаб. 07)

// --- Aggregator: паралельно опитує три сервіси
var aggregator = builder.AddDotnetProject("aggregator", "../Platform.Aggregator/Platform.Aggregator.csproj")
    .WithReference(orders).WithReference(catalog).WithReference(reviews)
    .WithReference(redis).WaitFor(redis)
    .WaitFor(orders).WaitFor(catalog).WaitFor(reviews)
    .WithHttpHealthCheck("/health");                                     // стан у Dashboard; WaitFor чекає Healthy (Лаб. 07)

// --- Gateway (YARP): єдина точка входу на фіксованому порту 5000. Порядок: БД → сервіси → Aggregator → Gateway
builder.AddDotnetProject("gateway", "../Platform.ApiGateway/Platform.ApiGateway.csproj")
    .WithHttpEndpoint(port: 5000, name: "public")
    .WithReference(orders).WithReference(catalog).WithReference(reviews).WithReference(aggregator)
    .WithReference(auth)
    .WaitFor(aggregator).WaitFor(auth)
    .WithHttpHealthCheck("/health", endpointName: "public")
    .WithExternalHttpEndpoints();

builder.Build().Run();
