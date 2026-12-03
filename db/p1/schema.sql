-- Проєкт №1 · контекст Orders · SQL Server (доступ через ADO.NET / Dapper)
-- Ідемпотентно: повторний запуск нічого не ламає.
-- Зв'язки: Customers 1:1 CustomerProfiles · Customers 1:N Orders · Orders M:N Products (через OrderItems)

IF OBJECT_ID(N'dbo.Customers') IS NULL
CREATE TABLE dbo.Customers (
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customers PRIMARY KEY,
    FullName   NVARCHAR(200) NOT NULL,
    Email      NVARCHAR(200) NOT NULL,
    CreatedAt  DATETIME2     NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy  NVARCHAR(100) NOT NULL CONSTRAINT DF_Customers_CreatedBy DEFAULT N'system',
    UpdatedAt  DATETIME2     NULL,
    UpdatedBy  NVARCHAR(100) NULL,
    IsDeleted  BIT           NOT NULL CONSTRAINT DF_Customers_IsDeleted DEFAULT 0,
    RowVersion ROWVERSION    NOT NULL,
    CONSTRAINT CK_Customers_Email CHECK (Email LIKE N'%_@_%._%')
);
GO
-- UNIQUE лише серед не видалених записів (м'яке видалення не блокує повторну реєстрацію)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Customers_Email')
    CREATE UNIQUE INDEX UX_Customers_Email ON dbo.Customers(Email) WHERE IsDeleted = 0;
GO

-- 1:1 — FK є водночас PK залежної таблиці
IF OBJECT_ID(N'dbo.CustomerProfiles') IS NULL
CREATE TABLE dbo.CustomerProfiles (
    CustomerId BIGINT        NOT NULL CONSTRAINT PK_CustomerProfiles PRIMARY KEY
               CONSTRAINT FK_CustomerProfiles_Customers REFERENCES dbo.Customers(Id) ON DELETE CASCADE,
    Phone      NVARCHAR(30)  NULL,
    City       NVARCHAR(100) NULL,
    Address    NVARCHAR(300) NULL,
    UpdatedAt  DATETIME2     NULL
);
GO

-- Products у контексті Orders: власник Stock — Orders (склад);
-- Name/Price — дубль із Catalog (оновлюється подією ProductPriceChanged, Лаб. 08).
IF OBJECT_ID(N'dbo.Products') IS NULL
CREATE TABLE dbo.Products (
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Products PRIMARY KEY,
    CatalogId  BIGINT        NULL,          -- Id товару в базі Catalog (без FK між базами!)
    Name       NVARCHAR(200) NOT NULL,
    Price      DECIMAL(18,2) NOT NULL CONSTRAINT CK_Products_Price CHECK (Price >= 0),
    Stock      INT           NOT NULL CONSTRAINT CK_Products_Stock CHECK (Stock >= 0),
    CreatedAt  DATETIME2     NOT NULL CONSTRAINT DF_Products_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy  NVARCHAR(100) NOT NULL CONSTRAINT DF_Products_CreatedBy DEFAULT N'system',
    UpdatedAt  DATETIME2     NULL,
    UpdatedBy  NVARCHAR(100) NULL,
    IsDeleted  BIT           NOT NULL CONSTRAINT DF_Products_IsDeleted DEFAULT 0,
    RowVersion ROWVERSION    NOT NULL       -- паралельне списання залишку
);
GO

-- 1:N — FK на боці «багатьох»
IF OBJECT_ID(N'dbo.Orders') IS NULL
CREATE TABLE dbo.Orders (
    Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY,
    CustomerId BIGINT        NOT NULL CONSTRAINT FK_Orders_Customers REFERENCES dbo.Customers(Id), -- без каскаду: історія замовлень зберігається
    Status     NVARCHAR(20)  NOT NULL CONSTRAINT DF_Orders_Status DEFAULT N'New'
               CONSTRAINT CK_Orders_Status CHECK (Status IN (N'New', N'Confirmed', N'Shipped', N'Cancelled')),
    Total      DECIMAL(18,2) NOT NULL CONSTRAINT DF_Orders_Total DEFAULT 0 CONSTRAINT CK_Orders_Total CHECK (Total >= 0),
    CreatedAt  DATETIME2     NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy  NVARCHAR(100) NOT NULL CONSTRAINT DF_Orders_CreatedBy DEFAULT N'system',
    UpdatedAt  DATETIME2     NULL,
    UpdatedBy  NVARCHAR(100) NULL,
    IsDeleted  BIT           NOT NULL CONSTRAINT DF_Orders_IsDeleted DEFAULT 0,
    RowVersion ROWVERSION    NOT NULL       -- конкурентна зміна статусу
);
GO
-- запит «замовлення клієнта, новіші першими» (GET /api/customers/{id}/orders)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_CustomerId_CreatedAt')
    CREATE INDEX IX_Orders_CustomerId_CreatedAt ON dbo.Orders(CustomerId, CreatedAt DESC) INCLUDE (Status, Total) WHERE IsDeleted = 0;
-- запит «замовлення у статусі New» (черга підтвердження)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Orders_Status')
    CREATE INDEX IX_Orders_Status ON dbo.Orders(Status) WHERE IsDeleted = 0;
GO

-- M:N Orders↔Products — проміжна таблиця з двома FK + знімок назви й ціни
IF OBJECT_ID(N'dbo.OrderItems') IS NULL
CREATE TABLE dbo.OrderItems (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OrderItems PRIMARY KEY,
    OrderId     BIGINT        NOT NULL CONSTRAINT FK_OrderItems_Orders REFERENCES dbo.Orders(Id) ON DELETE CASCADE, -- позиції живуть лише разом із замовленням
    ProductId   BIGINT        NOT NULL CONSTRAINT FK_OrderItems_Products REFERENCES dbo.Products(Id),
    ProductName NVARCHAR(200) NOT NULL,  -- знімок на момент замовлення
    UnitPrice   DECIMAL(18,2) NOT NULL CONSTRAINT CK_OrderItems_Price CHECK (UnitPrice >= 0),
    Quantity    INT           NOT NULL CONSTRAINT CK_OrderItems_Qty CHECK (Quantity > 0),
    CONSTRAINT UQ_OrderItems_Order_Product UNIQUE (OrderId, ProductId)
);
GO
-- multi-mapping «замовлення з позиціями» (JOIN по OrderId) — покривається UQ_OrderItems_Order_Product (OrderId першим)
-- «у яких замовленнях є товар» (перевірка перед видаленням товару)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrderItems_ProductId')
    CREATE INDEX IX_OrderItems_ProductId ON dbo.OrderItems(ProductId);
GO

-- Лаб. 08: ідемпотентність споживача подій Каталогу (EventId — первинний ключ; вставка й оновлення в одній транзакції)
IF OBJECT_ID(N'dbo.ProcessedEvents', N'U') IS NULL
CREATE TABLE dbo.ProcessedEvents (
    EventId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ProcessedEvents PRIMARY KEY,
    EventType   NVARCHAR(100)    NOT NULL,
    ProcessedAt DATETIME2        NOT NULL CONSTRAINT DF_ProcessedEvents_ProcessedAt DEFAULT SYSUTCDATETIME()
);
GO
