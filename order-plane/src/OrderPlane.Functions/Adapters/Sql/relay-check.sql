-- Proves the relay database matches the data model where the deploy can see it, and fails the deploy
-- if not: the eight tables exist, and the order plane's user can read but can't update an insert-only table.
-- Run by the deploy as the server's Entra admin, after relay-users.sql (ADR-0026 §3).

SET NOCOUNT ON;

DECLARE @missing nvarchar(400) = (
    SELECT STRING_AGG(expected.name, N', ')
    FROM (VALUES
        (N'PosCustomers'), (N'PosStores'), (N'PlatformStores'), (N'PosStoreBreakers'),
        (N'Orders'), (N'OrderVersions'), (N'OutboxMessages'), (N'ProcessingResults')
    ) AS expected(name)
    WHERE OBJECT_ID(N'dbo.' + expected.name, N'U') IS NULL
);

IF @missing IS NOT NULL
BEGIN
    DECLARE @tablesMessage nvarchar(500) = N'Missing tables: ' + @missing;
    THROW 50001, @tablesMessage, 1;
END;

DECLARE @readError int = 0;
DECLARE @updateError int = 0;

EXECUTE AS USER = 'func-order-plane';
BEGIN TRY
    DECLARE @rows int = (SELECT COUNT(*) FROM (SELECT TOP (0) Id FROM dbo.Orders) AS anyRow);
END TRY
BEGIN CATCH
    SET @readError = ERROR_NUMBER();
END CATCH;
BEGIN TRY
    -- No row matches, but the permission check runs before any row is read.
    UPDATE dbo.OrderVersions SET Version = Version WHERE 1 = 0;
END TRY
BEGIN CATCH
    SET @updateError = ERROR_NUMBER();
END CATCH;
REVERT;

IF @readError <> 0
BEGIN
    DECLARE @readMessage nvarchar(200) =
        N'func-order-plane should read dbo.Orders, but got error ' + CAST(@readError AS nvarchar(10)) + N'.';
    THROW 50002, @readMessage, 1;
END;

-- 229: permission denied, the DENY UPDATE from relay-users.sql.
IF @updateError <> 229
BEGIN
    DECLARE @updateMessage nvarchar(200) =
        N'func-order-plane should get error 229 on UPDATE dbo.OrderVersions, but got '
        + CAST(@updateError AS nvarchar(10)) + N' (0 means the update was allowed).';
    THROW 50003, @updateMessage, 1;
END;

PRINT N'Relay database checked: 8 tables, and func-order-plane is denied UPDATE on dbo.OrderVersions.';
