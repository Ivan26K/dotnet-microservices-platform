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
