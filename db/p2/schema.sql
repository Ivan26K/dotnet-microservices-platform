-- Проєкт №2 · контекст Catalog · SQL Server (доступ через EF Core, Лаб. 03)
-- Зв'язки: Products 1:1 ProductDetails · Categories 1:N Products · Products M:N Tags (ProductTags з власним полем AddedAt)
IF OBJECT_ID(N'dbo.Categories') IS NULL
CREATE TABLE dbo.Categories (
    Id   INT IDENTITY PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL CONSTRAINT UQ_Categories_Name UNIQUE,
    Slug NVARCHAR(100) NOT NULL CONSTRAINT UQ_Categories_Slug UNIQUE
);
IF OBJECT_ID(N'dbo.Brands') IS NULL
CREATE TABLE dbo.Brands (
    Id   INT IDENTITY PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL CONSTRAINT UQ_Brands_Name UNIQUE
);
IF OBJECT_ID(N'dbo.Products') IS NULL
CREATE TABLE dbo.Products (
    Id         BIGINT IDENTITY PRIMARY KEY,
    Sku        NVARCHAR(50)  NOT NULL CONSTRAINT UQ_Products_Sku UNIQUE,
    Name       NVARCHAR(200) NOT NULL,
    Price      DECIMAL(18,2) NOT NULL CONSTRAINT CK_Catalog_Products_Price CHECK (Price >= 0),
    CategoryId INT NOT NULL REFERENCES dbo.Categories(Id),
    BrandId    INT NULL REFERENCES dbo.Brands(Id) ON DELETE SET NULL,
    CreatedAt  DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    IsDeleted  BIT NOT NULL DEFAULT 0,
    RowVersion ROWVERSION
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Products_CategoryId_Price')
    CREATE INDEX IX_Products_CategoryId_Price ON dbo.Products(CategoryId, Price); -- фільтр каталогу за категорією й ціною
IF OBJECT_ID(N'dbo.ProductDetails') IS NULL
CREATE TABLE dbo.ProductDetails (
    ProductId   BIGINT PRIMARY KEY REFERENCES dbo.Products(Id) ON DELETE CASCADE, -- 1:1
    Description NVARCHAR(MAX) NULL,
    WeightGrams INT NULL CHECK (WeightGrams > 0),
    WarrantyMonths INT NOT NULL DEFAULT 12 CHECK (WarrantyMonths BETWEEN 0 AND 120)
);
IF OBJECT_ID(N'dbo.Tags') IS NULL
CREATE TABLE dbo.Tags (
    Id   INT IDENTITY PRIMARY KEY,
    Name NVARCHAR(50) NOT NULL CONSTRAINT UQ_Tags_Name UNIQUE
);
IF OBJECT_ID(N'dbo.ProductTags') IS NULL
CREATE TABLE dbo.ProductTags (
    ProductId BIGINT NOT NULL REFERENCES dbo.Products(Id) ON DELETE CASCADE,
    TagId     INT    NOT NULL REFERENCES dbo.Tags(Id) ON DELETE CASCADE,
    AddedAt   DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),   -- власне поле M:N
    PRIMARY KEY (ProductId, TagId)
);
