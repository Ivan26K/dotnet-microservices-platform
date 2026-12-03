-- Проєкт №2 · довідникові та тестові дані (ідемпотентно)
IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Slug = N'laptops')     INSERT dbo.Categories (Name, Slug) VALUES (N'Ноутбуки', N'laptops');
IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Slug = N'peripherals') INSERT dbo.Categories (Name, Slug) VALUES (N'Периферія', N'peripherals');
IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Slug = N'monitors')    INSERT dbo.Categories (Name, Slug) VALUES (N'Монітори', N'monitors');
IF NOT EXISTS (SELECT 1 FROM dbo.Brands WHERE Name = N'Lenovo')   INSERT dbo.Brands (Name) VALUES (N'Lenovo');
IF NOT EXISTS (SELECT 1 FROM dbo.Brands WHERE Name = N'Logitech') INSERT dbo.Brands (Name) VALUES (N'Logitech');
IF NOT EXISTS (SELECT 1 FROM dbo.Tags WHERE Name = N'new')  INSERT dbo.Tags (Name) VALUES (N'new');
IF NOT EXISTS (SELECT 1 FROM dbo.Tags WHERE Name = N'sale') INSERT dbo.Tags (Name) VALUES (N'sale');
IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Sku = N'NB-001')
    INSERT dbo.Products (Sku, Name, Price, CategoryId, BrandId)
    SELECT N'NB-001', N'Ноутбук', 32000, c.Id, b.Id FROM dbo.Categories c, dbo.Brands b WHERE c.Slug = N'laptops' AND b.Name = N'Lenovo';
IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Sku = N'MS-001')
    INSERT dbo.Products (Sku, Name, Price, CategoryId, BrandId)
    SELECT N'MS-001', N'Мишка', 450, c.Id, b.Id FROM dbo.Categories c, dbo.Brands b WHERE c.Slug = N'peripherals' AND b.Name = N'Logitech';
INSERT dbo.ProductDetails (ProductId, Description, WeightGrams)
SELECT p.Id, N'14", 16 GB RAM', 1400 FROM dbo.Products p WHERE p.Sku = N'NB-001' AND NOT EXISTS (SELECT 1 FROM dbo.ProductDetails d WHERE d.ProductId = p.Id);
INSERT dbo.ProductTags (ProductId, TagId)
SELECT p.Id, t.Id FROM dbo.Products p, dbo.Tags t WHERE p.Sku = N'NB-001' AND t.Name = N'new'
  AND NOT EXISTS (SELECT 1 FROM dbo.ProductTags x WHERE x.ProductId = p.Id AND x.TagId = t.Id);
