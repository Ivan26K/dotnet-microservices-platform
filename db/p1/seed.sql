-- Проєкт №1 · seed (ідемпотентно: перед вставкою перевіряється наявність запису)
IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = N'ivan@example.com')
    INSERT INTO dbo.Customers (FullName, Email) VALUES (N'Іван Петренко', N'ivan@example.com');
IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = N'obrien@example.com')
    INSERT INTO dbo.Customers (FullName, Email) VALUES (N'Conor O''Brien', N'obrien@example.com');

INSERT INTO dbo.CustomerProfiles (CustomerId, Phone, City)
SELECT c.Id, N'+380501112233', N'Чернівці' FROM dbo.Customers c
WHERE c.Email = N'ivan@example.com' AND NOT EXISTS (SELECT 1 FROM dbo.CustomerProfiles p WHERE p.CustomerId = c.Id);

MERGE dbo.Products AS t
USING (VALUES (1, N'Ноутбук', 32000.00, 10), (2, N'Мишка', 450.00, 100),
              (3, N'Клавіатура', 1200.00, 50), (4, N'Монітор', 8500.00, 3)) AS s(CatalogId, Name, Price, Stock)
ON t.CatalogId = s.CatalogId
WHEN NOT MATCHED THEN INSERT (CatalogId, Name, Price, Stock) VALUES (s.CatalogId, s.Name, s.Price, s.Stock);
GO
