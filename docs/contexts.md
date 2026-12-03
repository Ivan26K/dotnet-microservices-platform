# Контексти та ERD

Домен — **інтернет-магазин електроніки**. Три обмежені контексти, кожен зі своєю базою; посилання між базами — лише Id-стовпці без FOREIGN KEY.

| Контекст | Проєкт | База | Технологія доступу | Сутності |
|---|---|---|---|---|
| **Orders** (замовлення й склад) | №1 | `OrdersDb` (SQL Server) | ADO.NET + Dapper | Customers, CustomerProfiles, Products (складська копія), Orders, OrderItems |
| **Catalog** (каталог) | №2 | `CatalogDb` (SQL Server) | EF Core | Categories, Brands, Products, ProductDetails, Tags, ProductTags |
| **Reviews** (відгуки) | №3 | `ReviewsDb` (MongoDB) | MongoDB.Driver | users, reviews, productRatings |

## ERD — Проєкт №1 (OrdersDb)

```mermaid
erDiagram
    Customers ||--o| CustomerProfiles : "1:1 (PK = FK)"
    Customers ||--o{ Orders : "1:N"
    Orders ||--|{ OrderItems : "1:N"
    Products ||--o{ OrderItems : "1:N"
    Customers { bigint Id PK
        nvarchar FullName
        nvarchar Email "UNIQUE where IsDeleted=0"
        datetime2 CreatedAt
        bit IsDeleted
        rowversion RowVersion }
    CustomerProfiles { bigint CustomerId PK, FK
        nvarchar Phone
        nvarchar City }
    Products { bigint Id PK
        bigint CatalogId "Id з CatalogDb, без FK"
        nvarchar Name "дубль з Catalog"
        decimal Price "дубль з Catalog"
        int Stock "CHECK >= 0" }
    Orders { bigint Id PK
        bigint CustomerId FK
        nvarchar Status "New|Confirmed|Shipped|Cancelled"
        decimal Total
        rowversion RowVersion }
    OrderItems { bigint Id PK
        bigint OrderId FK
        bigint ProductId FK
        nvarchar ProductName "знімок"
        decimal UnitPrice "знімок"
        int Quantity "CHECK > 0" }
```
Orders M:N Products реалізовано через проміжну таблицю **OrderItems** (два FK + UNIQUE(OrderId, ProductId)).

## ERD — Проєкт №2 (CatalogDb)

```mermaid
erDiagram
    Categories ||--o{ Products : "1:N"
    Brands |o--o{ Products : "1:N (SET NULL)"
    Products ||--o| ProductDetails : "1:1"
    Products ||--o{ ProductTags : ""
    Tags ||--o{ ProductTags : "M:N + AddedAt"
```

## Проєкт №3 (ReviewsDb, MongoDB)

- **reviews** — *embedding*: масив `comments[]` і піддокумент `productSnapshot` (денормалізована назва/ціна з Catalog).
- **users** — *referencing*: `reviews.userId` → `users._id`; документи мають різні набори полів (`country` лише в частини).
- **productRatings** — *гібрид*: денормалізований агрегат (`average`, `reviewsCount`, `productName`) + масив посилань `lastReviewIds`.

Приклад документа `reviews`:
```json
{ "_id": "ObjectId(...)", "productId": 1, "userId": "ObjectId(...)", "rating": 5,
  "text": "Чудовий ноутбук", "productSnapshot": { "name": "Ноутбук", "price": 32000 },
  "comments": [ { "author": "Conor O'Brien", "text": "Згоден!", "at": "2026-12-03T10:00:00Z" } ] }
```
