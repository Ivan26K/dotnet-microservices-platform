# Platform — інтернет-магазин електроніки на мікросервісах .NET

Навчальний проєкт курсу «Технології .NET у сучасній веб-інженерії». Кожна лабораторна — окрема гілка `lab-NN`.

## Предметна область і контексти

Магазин продає електроніку: клієнт оформлює замовлення з товарів каталогу, склад списує залишки, покупці залишають відгуки.

| Контекст | Відповідальність | База | Сутності |
|---|---|---|---|
| **Orders** (Проєкт №1) | клієнти, замовлення, складські залишки | SQL Server `OrdersDb` | Customers, CustomerProfiles, Products, Orders, OrderItems |
| **Catalog** (Проєкт №2) | асортимент, категорії, бренди, теги | SQL Server `CatalogDb` | Categories, Brands, Products, ProductDetails, Tags, ProductTags |
| **Reviews** (Проєкт №3) | відгуки та рейтинги | MongoDB `ReviewsDb` | users, reviews, productRatings |

Кожна сутність належить рівно одному контексту. **Між базами немає FOREIGN KEY**: посилання на іншу базу — звичайний стовпець з Id (`Orders.Products.CatalogId`, `reviews.productId`).

ERD та опис колекцій — у [docs/contexts.md](docs/contexts.md).

## Політика дублювання даних

| Дубльоване поле | Де зберігається копія | Власник (джерело істини) | Як підтримується узгодженість |
|---|---|---|---|
| `Product.Name`, `Product.Price` | `OrdersDb.Products` | Catalog | оновлення подією `ProductPriceChanged` (Лаб. 08) |
| `OrderItems.ProductName`, `OrderItems.UnitPrice` | `OrdersDb.OrderItems` | Catalog | **знімок** на момент створення замовлення, не оновлюється |
| `reviews.productSnapshot.name/price` | `ReviewsDb.reviews` | Catalog | **знімок** на момент написання відгуку |
| `productRatings.productName` | `ReviewsDb.productRatings` | Catalog | оновлення подією `ProductRenamed` |
| `productRatings.average`, `reviewsCount` | `ReviewsDb.productRatings` | Reviews (`reviews`) | перерахунок при додаванні відгуку |
| `users.customerId` | `ReviewsDb.users` | Orders (`Customers.Id`) | незмінний ідентифікатор, задається при реєстрації |

## Структура репозиторію

```
README.md
docs/                       ERD, опис контекстів
db/p1/                      Проєкт №1: schema.sql · procedures.sql · seed.sql
db/p2/                      Проєкт №2: schema.sql · seed.sql
db/p3/                      Проєкт №3 (MongoDB): collections.js · seed.js
Platform.slnx               одне рішення на всю платформу
Platform.AppHost/           оркестрація .NET Aspire
Services/Orders/            мікросервіс Orders (Api → Bll → Dal, Domain, Tests)
```

## Розгортання баз даних (порядок запуску)

**Проєкт №1 (OrdersDb)** — скрипти ідемпотентні, порядок: `schema.sql` → `procedures.sql` → `seed.sql`.
```bash
sqlcmd -S localhost -U sa -P <пароль> -Q "IF DB_ID('OrdersDb') IS NULL CREATE DATABASE OrdersDb"
sqlcmd -S localhost -U sa -P <пароль> -d OrdersDb -i db/p1/schema.sql
sqlcmd -S localhost -U sa -P <пароль> -d OrdersDb -i db/p1/procedures.sql
sqlcmd -S localhost -U sa -P <пароль> -d OrdersDb -i db/p1/seed.sql
```
При запуску через Aspire (нижче) API виконує ці самі три скрипти автоматично.

**Проєкт №2 (CatalogDb)**: `schema.sql` → `seed.sql` (аналогічно, база `CatalogDb`).

**Проєкт №3 (ReviewsDb)**:
```bash
mongosh "mongodb://localhost:27017" db/p3/collections.js
mongosh "mongodb://localhost:27017" db/p3/seed.js
```
Повторний запуск seed-скриптів не створює дублікатів (перевірка `IF NOT EXISTS` / `MERGE` / `upsert`).

---

## Лаб. 02 — мікросервіс Orders: тришарова архітектура на ADO.NET та Dapper

### Що потрібно для запуску
- .NET SDK 10 (`dotnet --version`)
- Docker Desktop (SQL Server піднімається в контейнері через Aspire)

### Запуск однією командою (Aspire)
```bash
dotnet run --project Platform.AppHost
```
AppHost піднімає контейнер SQL Server, створює базу `OrdersDb` і запускає `orders-api` з `WithReference(ordersDb)`.
При старті API виконує `db/p1/schema.sql → procedures.sql → seed.sql` (ідемпотентно).
Адреса API та стан ресурсів — в Aspire Dashboard (посилання в консолі); Swagger — `<адреса API>/swagger`.

Без Aspire: задайте рядок підключення змінною оточення та запустіть API:
```bash
export ConnectionStrings__OrdersDb="Server=localhost,1433;Database=OrdersDb;User Id=sa;Password=...;TrustServerCertificate=True"
dotnet run --project Services/Orders/Orders.Api
```
Ключ AutoMapper (Community, automapper.io) — `AutoMapper:LicenseKey` в appsettings або `AutoMapper__LicenseKey`.

### Схема рішення
```
Orders.Api  ──►  Orders.Bll  ──►  Orders.Dal  ──►  SQL Server (OrdersDb)
  контролери,      сервіси, DTO,     репозиторії, Unit of Work
  ProblemDetails   AutoMapper        ADO.NET + Dapper
        └──────── Orders.Domain (моделі, доменні винятки) ────────┘
```
| Шар | Вміст |
|---|---|
| `Orders.Domain` | моделі `Customer`, `Product`, `Order`, `OrderItem`; винятки `NotFoundException`, `BusinessConflictException`, `ValidationException` |
| `Orders.Dal` | `IGenericRepository<T>`; `AdoCustomerRepository` (чистий ADO.NET, не успадковує Generic); `BaseDapperRepository<T>` + `DapperProductRepository`, `DapperOrderRepository` (multi-mapping, `usp_ConfirmOrder`); `UnitOfWork`; `SqlErrorMapper` (50001→404, 50002/2601/2627→409) |
| `Orders.Bll` | DTO з DataAnnotations, `OrdersProfile` (AutoMapper), `CustomerService`, `ProductService`, `OrderService` |
| `Orders.Api` | тонкі контролери з атрибутною маршрутизацією, `DomainExceptionHandler` (IExceptionHandler + ProblemDetails з traceId), Swagger, Serilog |
| `Orders.Tests` | `AssertConfigurationIsValid`, unit-тести `OrderService` з Moq (NotFound, відкат при нестачі товару, знімок ціни) |

### Транзакції та рівень ізоляції
Бізнес-операція **«підтвердити замовлення»** (`POST /api/orders/{id}/confirm`) виконується в одній транзакції Unit of Work:
`usp_ConfirmOrder` змінює статус `New → Confirmed`, потім `ProductRepository` списує залишки. Нестача товару → `BusinessConflictException` → `Rollback` → статус лишається `New`, жоден залишок не змінено.
Створення замовлення (`Orders` + `OrderItems`, назва й ціна — знімок із `Products`) — теж одна транзакція.

Рівень ізоляції — **READ COMMITTED**: немає «брудного читання», але менше блокувань, ніж у REPEATABLE READ / SERIALIZABLE.
Гонку за залишком закриває атомарний `UPDATE ... WHERE Stock >= @qty`, а гонку за статусом — `UPDLOCK` у процедурі, тому вищий рівень (більше блокувань і ризик deadlock) не потрібен. Таймаут команд — стандартні 30 с SqlClient.

### Відповідність HTTP-статусів
| Статус | Коли |
|---|---|
| 201 + Location | POST створення (CreatedAtAction) |
| 200 | GET |
| 204 | підтвердження, PUT, DELETE (м'яке видалення) |
| 400 | помилка валідації DTO (DataAnnotations) або `ValidationException` |
| 404 | `NotFoundException` / THROW 50001 |
| 409 | `BusinessConflictException` / THROW 50002 / UNIQUE 2601, 2627 |

### Приклади запитів (curl)
```bash
API=http://localhost:5080   # адреса orders-api з Aspire Dashboard

curl $API/api/products
curl -X POST $API/api/customers -H "Content-Type: application/json" \
     -d '{"fullName":"Mary O'"'"'Brien","email":"mary@example.com"}'           # 201, апостроф не ламає SQL
curl -X POST $API/api/orders -H "Content-Type: application/json" \
     -d '{"customerId":1,"items":[{"productId":1,"quantity":1},{"productId":2,"quantity":2}]}'  # 201 + Location
curl -i -X POST $API/api/orders/1/confirm      # 204
curl -i -X POST $API/api/orders/1/confirm      # 409 ProblemDetails (повторне підтвердження)
curl -i $API/api/orders/999                    # 404 ProblemDetails
# відкат: 5 моніторів при залишку 3
curl -X POST $API/api/orders -H "Content-Type: application/json" \
     -d '{"customerId":1,"items":[{"productId":1,"quantity":1},{"productId":4,"quantity":5}]}'
curl -i -X POST $API/api/orders/2/confirm      # 409, статус лишається New, залишок ноутбука не змінено
```

### Тести
```bash
dotnet test Services/Orders/Orders.Tests
```

---

## Лаб. 03 — мікросервіс Catalog: тришарова архітектура на EF Core

### Запуск
```bash
dotnet run --project Platform.AppHost        # SQL Server + orders-api + catalog-api
```
`catalog-api` при старті застосовує міграції (`MigrateAsync`) і виконує програмний сідінг. Swagger — `<адреса catalog-api>/swagger`.

### Міграції (dotnet-ef)
```bash
dotnet tool install --global dotnet-ef
# створення (вже є в репозиторії: Services/Catalog/Catalog.Dal/Migrations/*_InitialCreate.cs)
dotnet ef migrations add InitialCreate --project Services/Catalog/Catalog.Dal --startup-project Services/Catalog/Catalog.Api --output-dir Migrations
# застосування до бази
dotnet ef database update --project Services/Catalog/Catalog.Dal --startup-project Services/Catalog/Catalog.Api
# SQL-скрипт (згенеровано: Services/Catalog/Catalog.Dal/Migrations/InitialCreate.sql)
dotnet ef migrations script --idempotent --project Services/Catalog/Catalog.Dal --startup-project Services/Catalog/Catalog.Api
```
Рядок підключення — `ConnectionStrings:CatalogDb` (appsettings.json або змінна `ConnectionStrings__CatalogDb`).

### Будова
| Шар | Вміст |
|---|---|
| `Catalog.Domain` | сутності `Product` (приватні setter-и, `ChangePrice`, `AddStock`, `RemoveStock`), `Category`, `Brand`, `ProductDetail` (1:1), `Tag`, `ProductTag` (M:N зі складеним ключем і полем `AddedAt`); винятки `DomainException`, `EntityNotFoundException`, `ConflictException`, `ValidationException` |
| `Catalog.Dal` | `CatalogDbContext` (`ApplyConfigurationsFromAssembly`), `Configurations/` (IEntityTypeConfiguration&lt;T&gt;: decimal(18,2), UNIQUE Sku, CHECK Price > 0, індекси, `HasData` довідників), `Migrations/`, `GenericRepository<T>`, `ProductRepository` (**Eager**: Include/ThenInclude), `CategoryRepository` (**Explicit**: `Entry().Collection().LoadAsync()`), `ProductTagRepository` (**LINQ M:N** через `ProductTag.AddedAt`), `UnitOfWork` (єдиний `SaveChangesAsync`), `DbInitializer` |
| `Catalog.Bll` | DTO, `CatalogProfile` (AutoMapper), FluentValidation-валідатори, специфікації `ProductsFilterSpec`, `LowStockProductsSpec` (Ardalis.Specification), `ProductService`, `CategoryService` |
| `Catalog.Api` | контролери, `GlobalExceptionHandler` (ProblemDetails), Serilog, Swagger, Dockerfile |

### Сідінг (ідемпотентний)
- **модельний** — `HasData` для Categories, Brands, Tags з фіксованими Id (у міграції);
- **програмний** — `DbInitializer.SeedAsync` після `MigrateAsync`: товар вставляється, лише якщо його SKU ще немає. Вимикається в Production (або `Seed:Enabled=false`).

### Пагінація, фільтрація, сортування
`GET /api/products?page=2&pageSize=5&search=Dell&categoryId=3&minPrice=1000&maxPrice=20000&inStock=true&sortBy=price&sortDir=desc`
- `page` ≥ 1, `pageSize` 1–100 (за замовчуванням 10); `sortBy` ∈ `name | price | createdAt`, `sortDir` ∈ `asc | desc` — інше → 400;
- фільтри, `ORDER BY` і `OFFSET/FETCH` будуються специфікацією й виконуються в SQL до `ToListAsync`; `totalCount` рахує `COUNT(*)` у БД;
- відповідь: `{ items, totalCount, page, pageSize, totalPages, hasNext, hasPrevious }`; ті самі метадані — у заголовку `X-Pagination`.

### Валідація та помилки
- DataAnnotations на DTO (Required, StringLength) → автоматичний 400; FluentValidation (формат SKU, ціна > 0, допустимі sortBy) викликається **явно** в контролері → `ValidationProblemDetails`;
- `EntityNotFoundException` → 404, `ValidationException` → 400, `ConflictException` / `DomainException` → 409; деталі 500 — лише в Development; виняток логується один раз в обробнику.

### Логування (Serilog)
Console sink, `Enrich.FromLogContext`, властивості `CorrelationId` (заголовок `X-Correlation-Id`), `RequestPath`, `Service`; `UseSerilogRequestLogging`; SQL-команди EF Core (`Microsoft.EntityFrameworkCore.Database.Command`) — Information. Рівні — у секції `Serilog` appsettings.json.
Перевірено: `GET /api/products/1` (eager) — **1** SQL-команда, `GET /api/categories/1` (explicit) — **2**.

### Приклади запитів
```bash
API=http://localhost:5090
curl "$API/api/products?page=2&pageSize=5"                      # 200, totalCount = 12
curl "$API/api/products?categoryId=3&sortBy=price&sortDir=desc"
curl -X POST $API/api/products -H "Content-Type: application/json" \
     -d '{"sku":"TB-001","name":"Tablet","price":15000,"categoryId":1,"initialStock":3}'   # 201 + Location
# той самий SKU ще раз → 409;  "name":"" → 400 з помилками по полях
curl -i $API/api/products/9999                                   # 404 ProblemDetails
curl -X POST $API/api/products/1/stock/remove -H "Content-Type: application/json" -d '{"quantity":99}'  # 409
curl $API/api/categories/1                                       # explicit loading
curl "$API/api/products/tagged/gaming?days=30"                   # M:N через ProductTags
curl "$API/api/products/low-stock?threshold=3"                   # друга специфікація
dotnet test Services/Catalog/Catalog.Tests
```

## Лаб. 04 — мікросервіс Reviews: Clean Architecture + CQRS (MediatR) + MongoDB

**Шари (залежності спрямовані всередину):**

| Проєкт | Вміст | Залежить від |
|---|---|---|
| `Reviews.Domain` | агрегат `Review` (приватна колекція `_comments`, інваріанти: 1 коментар не порожній, видаляє лише автор), `ReviewerProfile`; Value Objects `Author`, `Rating` (1–5), `ProductSnapshot`; доменні винятки; інтерфейси репозиторіїв | лише MongoDB.Bson (тип `ObjectId`), без атрибутів |
| `Reviews.Application` | команди/запити MediatR, валідатори FluentValidation (у т.ч. async-правило «один відгук на товар від автора»), pipeline-поведінки Logging → Validation → Performance, AutoMapper, DTO, `IReviewQueries` | Domain |
| `Reviews.Infrastructure` | `MongoDbContext`, BSON-мапінг через `BsonClassMap` (camelCase, VO через `MapCreator`, `Rating` як int, `decimal` → Decimal128), репозиторій з оптимістичною конкуренцією (`ReplaceOne` з фільтром `{_id, version}`), агрегаційні запити, індекси, ідемпотентний сідінг | Application, Domain |
| `Reviews.WebApi` | тонкий контролер (лише `ISender`), глобальний `IExceptionHandler` → ProblemDetails | Application, Infrastructure |

**CQRS.** Записи йдуть через агрегат і репозиторій, читання — через `IReviewQueries`, тобто через агрегаційні конвеєри
`$match → $sort → $skip → $limit → $project` (одразу у DTO, без завантаження агрегату). Рейтинг товару рахується через `$group`, пошук — через `$text`.

**Індекси** (`IndexCreationService`): `ux_product_author` (unique), `ix_product_createdAt`, `ix_rating`, текстовий `tx_text_product`, `users.ux_customerId` (unique, partial).

**API** (`/api/reviews`):

| Метод | Шлях | Відповіді |
|---|---|---|
| GET | `/api/reviews?productId&minRating&authorId&sortBy&sortDir&page&pageSize` | 200 `PagedResult` |
| GET | `/api/reviews/{id}` | 200, 400 (не ObjectId), 404 |
| GET | `/api/reviews/search?q=` | 200 |
| GET | `/api/products/{productId}/rating` | 200 (середнє, кількість, розподіл) |
| POST | `/api/reviews` | 201 + `Location`, 400 (валідація / дубль автора) |
| PUT | `/api/reviews/{id}` (з `expectedVersion`) | 200, 404, 409 (застаріла версія) |
| DELETE | `/api/reviews/{id}` | 204, 404 |
| POST | `/api/reviews/{id}/comments` | 201, 404 |

**Запуск:** `dotnet run --project Platform.AppHost` піднімає контейнер MongoDB (`ReviewsDb`) і `reviews-api`. Окремо можна так:
`docker run -d -p 27017:27017 mongo:7` → `dotnet run --project Services/Reviews/Reviews.WebApi`.

**Перевірено на реальній MongoDB:** 201 з `Location` та ObjectId; 400 для `rating: 10`, для невалідного id і для повторного відгуку того самого автора;
404; PUT з актуальною версією дає 200, повтор із застарілою дає 409; коментар 201; DELETE 204, повторний DELETE 404; пагінація
(`totalCount`, `page`); рейтинг; `$text`-пошук. Повторний старт не дублює дані («inserted 0 reviews»).
Модульні тести `Reviews.Tests`: 7/7.

## Лаб. 05 — платформа на .NET Aspire: ServiceDefaults, YARP Gateway, Aggregator, OpenTelemetry

**Структура рішення**

```
Platform.AppHost/          оркестрація (без бізнес-логіки): SQL Server + MongoDB у Docker, 3 сервіси, Aggregator, Gateway
Platform.ServiceDefaults/  Serilog, OpenTelemetry, health checks, service discovery, resilience, CorrelationId
Platform.ApiGateway/       YARP: єдина точка входу на http://localhost:5000
Platform.Aggregator/       Aggregator Pattern: повна картка замовлення
Services/Orders|Catalog|Reviews   мікросервіси з Лаб. 02–04
```

Залежності односпрямовані: AppHost посилається на всі проєкти, а сервіси, Gateway й Aggregator — лише на ServiceDefaults.

**Запуск однією командою** (потрібен запущений Docker Desktop):

```bash
dotnet user-secrets --project Platform.AppHost set "Parameters:sql-password" "<свій пароль, ≥8 символів>"
dotnet run --project Platform.AppHost --launch-profile http
```

Dashboard відкривається автоматично (посилання з токеном є в консолі). Порядок старту задано ланцюжками `WaitFor`: БД → orders/catalog/reviews → aggregator → gateway.

**AppHost:** `AddParameter("sql-password", secret: true)`; `AddSqlServer(...).WithDataVolume()` з базами `OrdersDb` і `CatalogDb`; `AddMongoDB(...).WithDataVolume()` з базою `ReviewsDb`.
Рядки підключення сервіси отримують як `ConnectionStrings:<ім'я бази>`, тож код читання конфігурації не змінювався, а резервні рядки в `appsettings.json` лишилися для запуску без Aspire.

**Інтеграція сервісів з мінімальними змінами.** У Program.cs кожного сервісу власний `UseSerilog(...)` замінено на `builder.AddServiceDefaults()`, а після `Build()` додано `app.MapDefaultEndpoints()` (CorrelationId, `/health`, `/alive`).
Бізнес-логіку не змінено. Єдиний виняток — Reviews: у `MongoDbContext` додано підписку `DiagnosticsActivityEventSubscriber`, щоб у trace з'являлися spans MongoDB.

**ServiceDefaults**
- Serilog як основний логер: `CompactJsonFormatter` у Console, `writeToProviders: true`, тож логи через провайдер OpenTelemetry потрапляють у Structured logs.
- Enrichers у Serilog: `ServiceName`, `EnvironmentName`, `MachineName`, `ThreadId`, `TraceId`/`SpanId`. Мінімальний рівень — Debug у Development; шумні категорії (EF Core, HttpClient, Polly) відфільтровано.
- OpenTelemetry: трасування ASP.NET Core, HttpClient, SqlClient (охоплює і Dapper, і EF Core), MongoDB, а також власні `ActivitySource`.
- Метрики: ASP.NET Core, HttpClient, runtime. Експорт OTLP вмикається, якщо задано `OTEL_EXPORTER_OTLP_ENDPOINT`. Семплювання задає `ParentBased(TraceIdRatio)`: 100 % за замовчуванням, частка налаштовується через `Telemetry:SamplingRatio`.
- `CorrelationIdMiddleware` бере `X-Correlation-Id` із запиту або генерує GUID. Він кладе значення в `LogContext`, у заголовок відповіді й у тег span, а також логує межі запиту.
- `CorrelationIdHandler` передає той самий id у всі вихідні виклики HttpClient. Для кожного HttpClient також увімкнено `AddStandardResilienceHandler()` і service discovery.

**API Gateway (YARP).** Маршрути `/api/orders`, `/api/customers` ведуть в orders-api; `/api/products`, `/api/categories` — у catalog-api; `/api/reviews` — у reviews-api; `/api/aggregator` — в aggregator (`Order: 1`, найвищий пріоритет).
- Кластери задано логічними іменами (`http://orders-api`), адреси підставляє `AddServiceDiscoveryDestinationResolver()`. Для каталогу налаштовано `RoundRobin`.
- Для маршрутів задано `ActivityTimeout`, `MaxRequestBodySize` і `Metadata` (Team, Version).
- Окремий middleware логує метод, шлях, маршрут, кластер, адресу призначення, статус, розмір і тривалість, а помилки forwarder-а — з причиною.

**Aggregator.** Typed HttpClients `OrdersClient`, `CatalogClient` і `ReviewsClient` працюють з адресами `https+http://<ресурс>`. Ендпоінт `GET /api/aggregator/orders/{id}/full`:
- спершу завантажує замовлення (якщо його немає — 404);
- потім паралельно, через `Task.WhenAll`, опитує catalog-api і reviews-api;
- кожен виклик загорнуто в `SafeAsync`: якщо сервіс недоступний, відповідь містить решту даних і пункт у `warnings`, а не 500.

Таймаути Aggregator короткі (спроба 2 с, загалом 5 с), щоб сервіс, який завис, не тримав запит 30 с. JSON віддається в camelCase без null-полів. Власний span `AggregateFullOrder` має теги `order.id` і `aggregation.partial`.

**Перевірено (end-to-end через Gateway, порт 5000)**

| Запит | Результат |
|---|---|
| `GET /api/orders/1`, `/api/products?page=1`, `/api/reviews`, `/api/customers/1` | 200 + `X-Correlation-Id` |
| запит із власним `X-Correlation-Id: test-123` | той самий id у відповіді |
| `POST /api/reviews` через Gateway | 201 |
| `GET /api/aggregator/orders/1/full` | 200: замовлення + дані каталогу + рейтинг і останні відгуки по кожній позиції |
| `GET /api/aggregator/orders/99999/full` | 404 ProblemDetails |
| reviews-api зупинено → `GET /api/aggregator/orders/1/full` | 200 за ~5 с, `"warnings": ["reviews-api is unavailable"]`, позиції без блоку `reviews` |
| `GET /health` | `Healthy` |

У Dashboard → Structured logs фільтр `CorrelationId = <id>` показує один ланцюжок записів:
gateway («Generated/Request started», «route aggregator → …: 200 in N ms») → aggregator («Calling orders-api…», «catalog-api responded in 32 ms», «reviews-api responded in 95 ms») → orders-api → catalog-api.
У Traces trace `gateway: GET /api/aggregator/{**catch-all}` містить spans aggregator, HTTP-викликів, SQL і MongoDB.

> Примітка про дані: `productId` у замовленнях відповідає ідентифікатору товару в каталозі (`CatalogId` у `db/p1/seed.sql`); Aggregator зіставляє позиції замовлення з товарами каталогу й відгуками саме за ним.

## Лаб. 06 — gRPC-виклики та дворівневе кешування (Memory + Redis)

**Інфраструктура.** AppHost додає `AddRedis("redis").WithDataVolume()`. Redis підключено до catalog-api та aggregator через `WithReference(redis).WaitFor(redis)`, тож рядок підключення приходить як `ConnectionStrings:redis`.
Кожен мікросервіс має окремий endpoint `grpc` (`WithHttpEndpoint(name: "grpc", env: "GRPC_PORT")`). REST лишається на HTTP/1.1, а gRPC без TLS отримує власний порт лише з HTTP/2 (`UseGrpcPort()` у ServiceDefaults).

**Дворівневий кеш** (`Platform.ServiceDefaults/Caching/TwoLevelCache.cs`, реєстрація `builder.AddTwoLevelCache("redis")`):
- L1 — `IMemoryCache` з `SizeLimit = 10 000` і `CompactionPercentage`. Кожен запис має `Size = 1`, sliding expiration для «гарячих» даних і absolute expiration для довідників.
- L2 — Redis через `AddRedisDistributedCache` (Aspire-інтеграція з health check і трасуванням); DTO серіалізуються через System.Text.Json.
- Cache-aside: L1 → L2 → БД, проміжні рівні заповнюються на зворотному шляху. L1 завжди коротший за L2: для товару 1 хв проти 10 хв, для категорій 5 хв проти 1 год.
- Якщо Redis недоступний, помилка логується, а L2 вимикається на 30 с. Сервіс працює далі з L1 і БД — повільніше, але не падає.
- Структуровані логи «Cache hit L1/L2», «Cache miss», «Cache invalidated {CacheKey}, reason {Reason}». Для кожної операції створюється span `cache get` з тегом `cache.hit`.
- Метрики `platform.cache.hits{level}`, `platform.cache.misses`, `platform.cache.invalidations`, `platform.cache.l2_errors` (Meter `Platform.Cache`) видно в Dashboard → Metrics. Hit ratio та статистика є в health check `cache-stats`.

**Каталог.** Кешування зроблено декораторами `CachedProductService` і `CachedCategoryService` поверх сервісів BLL з Лаб. 03, тож бізнес-логіка не змінювалась.
- Ключі `catalog:product:{id}` та `catalog:categories:all`.
- Update, AddStock, RemoveStock і Delete синхронно інвалідують ключ товару.
- `CacheWarmupService` (BackgroundService) прогріває категорії й перші товари під час старту та кожні 10 хв.

**gRPC-контракти.** Файли `Protos/catalog.proto`, `orders.proto` і `reviews.proto` лежать у відповідних сервісах (`GrpcServices="Server"`), а Aggregator підключає ті самі файли з `GrpcServices="Client"`.

| Сервіс | RPC |
|---|---|
| `catalog.CatalogService` | `GetProduct`, `GetProductsByIds` |
| `orders.OrdersService` | `GetOrder` (позиції, `google.protobuf.Timestamp`) |
| `reviews.ReviewsService` | `GetForProducts` (рейтинг + останні відгуки) |

gRPC-сервіси — це адаптери над тими самими сервісами BLL та MediatR-запитами, що й REST. Тому кеш Каталогу працює для обох протоколів.
- Невалідні запити повертають `InvalidArgument`, а неіснуючі записи — `NotFound`, а не Internal.
- `GrpcServerLoggingInterceptor` логує метод, статус і тривалість кожного виклику.

**Aggregator на gRPC.** Типізовані клієнти зареєстровано через `AddGrpcClient<...>(o => o.Address = new Uri("http://_grpc.catalog-api"))`: service discovery знаходить іменований endpoint `grpc`.
- Фабрика використовує HttpClient з налаштуваннями ServiceDefaults (resilience, `CorrelationIdHandler`), тож `X-Correlation-Id` потрапляє в метадані кожного gRPC-виклику. `GrpcClientLoggingInterceptor` логує «Calling … / responded in … ms».
- `GrpcOrderAggregator`: спершу `GetOrder`, потім паралельно `GetProductsByIds` і `GetForProducts` через `Task.WhenAll`, з deadline 3 с і `CancellationToken`. `RpcException` зі статусом Unavailable чи DeadlineExceeded потрапляє у `warnings`.
- `CachedFullOrderService`: кеш у Redis `aggregator:order:{id}:full` з TTL 30 с (коротше, ніж кеші сервісів) перевіряється до gRPC-викликів. Часткові відповіді не кешуються. Заголовок відповіді `X-Cache: HIT/MISS`.

Ендпоінти Aggregator:
- `GET /api/aggregator/orders/{id}/full` — gRPC + кеш;
- `…/full-grpc` — gRPC без кешу;
- `…/full-http` — HTTP REST з Лаб. 05, лишено для порівняння; обидва останні повертають `X-Elapsed-Ms`.

**Перевірено (через Gateway, порт 5000)**

| Сценарій | Результат |
|---|---|
| `GET /api/aggregator/orders/1/full` двічі | `X-Cache: MISS`, потім `X-Cache: HIT` |
| `GET /api/products/3` → `POST /api/products/3/stock/add {5}` → `GET` | `availableStock` 2 → 7: кеш інвалідовано синхронно |
| Redis зупинено → `GET /api/products/4` двічі | 200 за 5 с (таймаут Redis), далі 200 за 11 мс з L1; помилки не було |
| catalog-api зупинено → `…/full-grpc` | 200 за 3 с (deadline), `"warnings": ["catalog-api is unavailable"]`, позиції без блоку `catalog` |
| неіснуюче замовлення | gRPC `NotFound` → 404 ProblemDetails |
| gRPC проти HTTP, 10 послідовних запитів `…/full-grpc` і `…/full-http` | у середньому **49.9 мс (gRPC)** проти **58.4 мс (HTTP)** |

Затримки знято на локальній машині з усіма сервісами, тож різниця невелика. Основний виграш gRPC — одне мультиплексоване HTTP/2-з'єднання й бінарний формат, і він зростає з кількістю паралельних викликів і розміром відповідей.
Якщо змінити номер поля в `.proto` лише на сервері, клієнт перестає коректно читати це поле: формат визначають номери полів, а не імена. Тому номери після публікації не змінюються.

## Лаб. 07 — резильєнтність (Polly), бізнес-метрики та Health Checks

**Resilience.** ServiceDefaults додає `AddStandardResilienceHandler()` усім HttpClient. В Aggregator для кожного клієнта цей обробник спершу знімається (`RemoveAllResilienceHandlers()`, без нашарування), а потім ставиться власна політика (`Platform.Aggregator/Resilience/ResiliencePolicies.cs`):

| Клієнт | Retry | Таймаут спроби / загальний | Circuit breaker | Обґрунтування |
|---|---|---|---|---|
| catalog-api (HTTP) | 4, exp. від 200 мс + jitter | 2 с / 12 с | ≥30 % збоїв, min 3 запити, вікно 10 с, розмикання 15 с | Критичний: без цін і залишків картка неповна, тому більше повторів і чутливіший CB |
| orders-api (HTTP) | 2, exp. від 200 мс | 2 с / 7 с | ≥50 %, min 5, 10 с, 10 с | Основа відповіді, помірні повтори |
| reviews-api (HTTP) | 1, 100 мс | 1 с / 2,5 с | ≥50 %, min 3, 5 с, 10 с | Некритичний: швидка часткова відповідь замість очікування |
| gRPC-клієнти | `RetryPolicy` у `ServiceConfig` каналу: orders 3, catalog 4, reviews 2 спроби; лише `Unavailable`; backoff 200 мс…1 с ×2 | deadline 3 с на виклик | — | HTTP-обробник бачить 200 навіть для gRPC Unavailable, тому повтори задаються на рівні gRPC-каналу |

Як підібрано параметри:
- Повторюються лише ідемпотентні запити (`Retry.DisableForUnsafeHttpMethods()`).
- `SamplingDuration` ≥ 2 × таймаут спроби, а загальний таймаут більший за суму спроб і затримок.
- `MinimumThroughput` зменшено для навчального стенду: за замовчуванням потрібно 100 запитів, і CB не спрацював би.
- Переходи `OnOpened`, `OnHalfOpened`, `OnClosed` і кожен `OnRetry` логуються в категорію `Resilience.<pipeline>`.
- Meter `Polly` зареєстровано в ServiceDefaults, тож у Dashboard видно `resilience.polly.strategy.events` (фільтр `event.name`) і `resilience.polly.pipeline.duration`.

**Graceful degradation Redis.** Усі операції з Redis у `TwoLevelCache` та `CachedFullOrderService` обгорнуто в try/catch. Збій логується як Warning, і запит обслуговується з L1 або з джерела. Повторне підключення забезпечує Aspire-інтеграція.

**Бізнес-метрики.** Meter створюється через `IMeterFactory`, класи метрик зареєстровано як Singleton. Теги мають лише малу кардинальність (статус, операція, результат), без id.
- `Orders.Api`: `orders.created{order.status}`, `orders.confirmed`, `orders.deleted`, histogram `orders.operation.duration{operation,result}` (успішні й невдалі), ObservableGauge `orders.pending` (замовлення в статусі New, оновлюється раз на 15 с). Усе це в декораторі `MeteredOrderService`, BLL не змінено.
- `Catalog.Api`: `catalog.stock.changes{direction}`, `catalog.products.changed{operation}`, `catalog.operation.duration`.
- `Reviews.Api`: MediatR-поведінка `MetricsBehavior` → `reviews.requests{request,kind,result}`, `reviews.request.duration`, `reviews.created`.
- `Platform.Aggregator`: `aggregator.requests{transport,result=full|partial|not_found|cache_hit}`, `aggregator.duration`.

**Health checks**

| Сервіс | Readiness (`/health/ready`, тег `ready`, таймаут 5 с) |
|---|---|
| orders-api | `sqlserver-orders` (AspNetCore.HealthChecks.SqlServer) |
| catalog-api | `sqlserver-catalog`; `redis` → **Degraded** (кеш необов'язковий) |
| reviews-api | `mongodb-reviews` (AspNetCore.HealthChecks.MongoDb) |
| aggregator | `grpc-orders-api`, `grpc-catalog-api` (Unhealthy), `grpc-reviews-api` (Degraded): gRPC Health Checking Protocol, дедлайн 2 с, `RpcException` → статус |

- У кожному gRPC-сервісі є `AddGrpcHealthChecks()` + `MapGrpcHealthChecksService()`.
- `/health/live` перевіряє лише процес (тег `live`) і не залежить від БД. `/health/ready` повертає JSON з деталями кожної перевірки: 200 для Healthy і Degraded, 503 для Unhealthy. `/health` містить усі перевірки.
- AppHost: `WithHttpHealthCheck("/health")` для всіх сервісів, Aggregator і Gateway, тож Dashboard показує стан ресурсів, а `WaitFor` чекає Healthy.

## Лаб. 08 — подієва архітектура з RabbitMQ

Реалізує політику дублювання з Лаб. 01: Каталог — джерело істини, а Замовлення й Відгуки тримають копії й оновлюють їх подіями (eventual consistency).

**Топологія** (оголошується в коді під час старту, `Platform.ServiceDefaults/Messaging/Messaging.cs`):
- AppHost: `AddRabbitMQ("rabbitmq").WithDataVolume().WithManagementPlugin()` (UI на 15672). Брокер передається через `WithReference(rabbit)` у catalog-api, orders-api, reviews-api. У сервісах — `AddRabbitMQClient` (один `IConnection` на застосунок, канали окремо, RabbitMQ.Client 7 async).
- `catalog-events` — topic exchange з ключами `product.price_changed` і `product.renamed`.
- Черги `orders.catalog-sync` і `reviews.catalog-sync` (durable, binding `product.*`). Кожна має `x-dead-letter-exchange = catalog-events.dlx` і DLQ `<queue>.dlq`.
- Publisher не знає про споживачів, кілька черг отримують ту саму подію, а екземпляри одного сервісу конкурують за свою чергу.

**Події** (`Messaging/Events.cs`): незмінні record-и в минулому часі — `ProductPriceChanged`, `ProductRenamed`. Кожна містить `EventId`, `OccurredAt` і `CorrelationId`. Нові поля лише додаються.

**Publisher** (`RabbitMqEventPublisher`):
- JSON camelCase, `DeliveryMode = Persistent`, `MessageId = EventId`, `Type` = назва події, заголовок `x-correlation-id`.
- Контекст трасування записується в заголовки у форматі W3C `traceparent` (пропагатор OpenTelemetry). Span типу Producer.
- Каталог публікує подію в `CachedProductService.UpdateAsync` після збереження в БД, і лише якщо ціна чи назва справді змінилися. Між збереженням і публікацією подія може загубитися — гарантію дав би Transactional Outbox.

**Consumers** (`RabbitMqConsumer` — BackgroundService з власним каналом):
- `BasicQos(prefetch 10)`, `autoAck: false`, завершення за `stoppingToken`.
- Контекст трасування відновлюється з заголовків (`byte[]`), і стартує Activity типу Consumer з тегами `messaging.system` і `messaging.destination.name`. ActivitySource `Platform.Messaging` зареєстровано в ServiceDefaults, тож видно trace HTTP PUT → publish → process → SQL/MongoDB.
- **Orders** (`orders.catalog-sync`): `INSERT ProcessedEvents` (PK EventId) і `UPDATE Products SET Price|Name WHERE CatalogId = …` виконуються в одній SQL-транзакції. `OrderItems.UnitPrice` не змінюється, тож ціни в оформлених замовленнях лишаються незмінними. Повторна подія з тим самим EventId пропускається.
- **Reviews** (`reviews.catalog-sync`): `UpdateMany` встановлює `productSnapshot.name` (і `price`) в усіх відгуках про товар. Ідемпотентність забезпечує колекція `processedEvents` з `_id = EventId`: duplicate key означає, що подію вже оброблено.

**Повтори та DLQ**
- Некоректний JSON, невідомий тип чи `PermanentMessageException` → `BasicNackAsync(requeue: false)` → DLX → DLQ.
- Тимчасовий збій (БД недоступна, таймаут) → у чергу публікується копія з `x-retry-count + 1` (затримка 1, 2 с), а оригінал підтверджується. Після 3 спроб — nack → DLQ, де RabbitMQ додає заголовок `x-death`.
- Кожна спроба логується з EventType, MessageId і CorrelationId.
- Якщо зупинити orders-api, події накопичуються в durable-черзі й обробляються після запуску.

Схема Orders доповнена таблицею `dbo.ProcessedEvents` (`db/p1/schema.sql`, ідемпотентно).

## Лаб. 09 — автентифікація та авторизація (Частина 1: ASP.NET Identity + JWT)

**Auth Service** (`Services/Auth/Auth.Api`) працює на окремій базі `IdentityDb`. AppHost створює її як `sql.AddDatabase("IdentityDb")` і передає через `WithReference`.
- `ApplicationUser : IdentityUser`, `AuthDbContext : IdentityDbContext<ApplicationUser>`, власна таблиця `RefreshTokens`.
- EF-міграція `InitialIdentity` створює AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserTokens та інші таблиці й застосовується при старті.
- Identity: пароль ≥ 8 символів з цифрою й великою літерою, lockout після 5 невдалих спроб на 15 хв, унікальний email.
- Ролі `User` і `Admin` створюються при старті. Адміністратор `admin@platform.local` теж створюється при старті; його пароль — параметр-секрет AppHost `admin-password`.
- JWT-секрет — параметр-секрет AppHost `jwt-secret`. Він передається як `Jwt__SecretKey` в Auth Service і в усі мікросервіси й у коді не зберігається.

**`IJwtTokenService`**: `GenerateAccessToken`, `GenerateRefreshToken`, `ValidateToken`.
- Access token живе 15 хв (claims `sub`, `unique_name`, `email`, `jti`, ролі) і повертається в тілі відповіді.
- Refresh token живе 7 днів, генерується як криптовипадкові 64 байти. У БД зберігається лише SHA-256 хеш, клієнту токен віддається в **HttpOnly cookie** (`SameSite=Strict`, `Path=/auth`).
- **Rotation**: кожен `refresh` відкликає старий токен (`ReplacedByTokenHash`) і видає новий. Якщо хтось повторно використає вже відкликаний токен, відкликаються всі токени користувача (reuse detection).

**Endpoints** (через Gateway: `/auth/**` і `/users/**` → auth-api):

| Endpoint | Доступ | Опис |
|---|---|---|
| `POST /auth/register` | guest | створює користувача з роллю User; посилання підтвердження email → лог (dev email sender) |
| `POST /auth/confirm-email` | guest | одноразовий токен Identity |
| `POST /auth/login` | guest | 200 + access token + cookie; 401 невірні дані; 423 lockout; 403 email не підтверджено |
| `POST /auth/refresh` | cookie | rotation |
| `POST /auth/revoke` | User | відкликає всі refresh-токени користувача |
| `POST /auth/logout` | — | відкликає поточний refresh token, видаляє cookie |
| `POST /auth/forgot-password` → `POST /auth/reset-password` | guest | одноразовий токен; після скидання всі refresh-токени відкликаються |
| `GET /users/me` | User | профіль і ролі |
| `GET /users`, `POST /users/{id}/roles`, `DELETE /users/{id}/roles/{role}` | Admin | керування ролями |

**Захист мікросервісів.** `AddJwtAuthentication()` у ServiceDefaults валідує issuer, audience, підпис і термін дії. `UseApiWriteProtection()` діє в orders-api, catalog-api і reviews-api:

| Операція | guest | User | Admin |
|---|---|---|---|
| `GET /api/**` | 200 | 200 | 200 |
| `POST/PUT/PATCH /api/**` | 401 | 2xx | 2xx |
| `DELETE /api/**` | 401 | 403 | 2xx |

Gateway пересилає заголовок `Authorization` без змін. Внутрішні gRPC-виклики Aggregator (окремий порт) цей захист не зачіпає.

> Частини 2 (Duende IdentityServer) і 3 (Keycloak + Pulumi) не реалізовано.

## Lab 10 — Kubernetes (Aspir8 + ручний деплой)
- `aspirate-output/` — маніфести з `aspirate generate` для всієї платформи (Deployments, Services, ConfigMaps для сервісів, Gateway, Aggregator, інфраструктура); секрети лише через secretGenerator з локальних файлів поза git.
- `Services/Catalog/Catalog.Api/Dockerfile`, `Platform.ApiGateway/Dockerfile` — багатоетапні (sdk → aspnet, restore окремим шаром).
- `deploy/k8s/` — ручні Deployment (replicas 2, проби /health/live, /health/ready) + ClusterIP Service + ConfigMap `services__<name>__http__0`; секрети через `kubectl create secret`.
- Health endpoints мапляться в `MapDefaultEndpoints` у всіх середовищах.
