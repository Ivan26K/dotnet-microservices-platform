-- Проєкт №1 · збережувані процедури (CREATE OR ALTER — ідемпотентно)
-- Коди помилок: 50001 — не знайдено (→ 404), 50002 — бізнес-конфлікт (→ 409)

CREATE OR ALTER PROCEDURE dbo.usp_Customer_Create
    @FullName NVARCHAR(200), @Email NVARCHAR(200), @CreatedBy NVARCHAR(100) = N'system', @Id BIGINT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = @Email AND IsDeleted = 0)
        THROW 50002, N'Клієнт із таким email уже існує', 1;
    INSERT INTO dbo.Customers (FullName, Email, CreatedBy) VALUES (@FullName, @Email, @CreatedBy);
    SET @Id = SCOPE_IDENTITY();
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Customer_SoftDelete @Id BIGINT, @UpdatedBy NVARCHAR(100) = N'system'
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Customers SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UpdatedBy
    WHERE Id = @Id AND IsDeleted = 0;
    IF @@ROWCOUNT = 0 THROW 50001, N'Клієнта не знайдено', 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Product_AdjustStock @ProductId BIGINT, @Delta INT, @RowVersion BINARY(8) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Id = @ProductId AND IsDeleted = 0)
        THROW 50001, N'Товар не знайдено', 1;
    UPDATE dbo.Products SET Stock = Stock + @Delta, UpdatedAt = SYSUTCDATETIME()
    WHERE Id = @ProductId AND Stock + @Delta >= 0 AND (@RowVersion IS NULL OR RowVersion = @RowVersion);
    IF @@ROWCOUNT = 0 THROW 50002, N'Недостатньо товару або запис змінено паралельно', 1;
END
GO

-- Транзакційна зміна статусу: New → Confirmed (керована помилка на недопустимому переході)
CREATE OR ALTER PROCEDURE dbo.usp_ConfirmOrder @OrderId BIGINT, @UpdatedBy NVARCHAR(100) = N'system'
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRANSACTION;   -- вкладається в зовнішню транзакцію Unit of Work, якщо вона є
        DECLARE @Status NVARCHAR(20) =
            (SELECT Status FROM dbo.Orders WITH (UPDLOCK, ROWLOCK) WHERE Id = @OrderId AND IsDeleted = 0);
        IF @Status IS NULL BEGIN ROLLBACK; THROW 50001, N'Замовлення не знайдено', 1; END
        IF @Status <> N'New' BEGIN ROLLBACK; THROW 50002, N'Підтвердити можна лише замовлення в статусі New', 1; END
        UPDATE dbo.Orders SET Status = N'Confirmed', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UpdatedBy WHERE Id = @OrderId;
    COMMIT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_CancelOrder @OrderId BIGINT, @UpdatedBy NVARCHAR(100) = N'system'
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRANSACTION;
        DECLARE @Status NVARCHAR(20) =
            (SELECT Status FROM dbo.Orders WITH (UPDLOCK, ROWLOCK) WHERE Id = @OrderId AND IsDeleted = 0);
        IF @Status IS NULL BEGIN ROLLBACK; THROW 50001, N'Замовлення не знайдено', 1; END
        IF @Status NOT IN (N'New', N'Confirmed') BEGIN ROLLBACK; THROW 50002, N'Скасувати можна лише New або Confirmed', 1; END
        -- повернення залишків для вже підтвердженого замовлення
        IF @Status = N'Confirmed'
            UPDATE p SET p.Stock = p.Stock + i.Quantity, p.UpdatedAt = SYSUTCDATETIME()
            FROM dbo.Products p JOIN dbo.OrderItems i ON i.ProductId = p.Id WHERE i.OrderId = @OrderId;
        UPDATE dbo.Orders SET Status = N'Cancelled', UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UpdatedBy WHERE Id = @OrderId;
    COMMIT;
END
GO
