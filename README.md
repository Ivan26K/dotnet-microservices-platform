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

