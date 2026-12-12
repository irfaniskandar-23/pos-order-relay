-- The order plane's and the ops portal's database users and their grants, from the data model's
-- relay script (docs/architecture/data-model.md, Databases).
-- Run by the deploy as the server's Entra admin, after the migration bundle (ADR-0026 §3).
-- Safe to run again: every deploy runs it.
-- Variables: OrderPlaneClientId and OpsPortalClientId, the client IDs of the two user-assigned identities.

SET NOCOUNT ON;

-- An Entra principal's SID is its client ID as binary(16): the mapping Learn reads back with
-- CAST(CAST(sid AS varbinary(16)) AS uniqueidentifier).
DECLARE @sid varbinary(16) = CAST(CAST('$(OrderPlaneClientId)' AS uniqueidentifier) AS varbinary(16));

-- A rebuilt identity gets a new client ID: the old user would then belong to nobody.
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'func-order-plane' AND sid <> @sid)
BEGIN
    DROP USER [func-order-plane];
END;

-- WITH SID needs a constant, so the statement is built here. TYPE = E: a user or an application,
-- created without a directory lookup (CREATE USER, example K).
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'func-order-plane')
BEGIN
    DECLARE @create nvarchar(200) =
        N'CREATE USER [func-order-plane] WITH SID = ' + CONVERT(nvarchar(34), @sid, 1) + N', TYPE = E;';
    EXEC (@create);
END;

GRANT SELECT, INSERT, UPDATE ON SCHEMA::dbo TO [func-order-plane];   -- no DELETE: nothing deletes order data
DENY  UPDATE ON dbo.OrderVersions     TO [func-order-plane];         -- insert-only tables
DENY  UPDATE ON dbo.ProcessingResults TO [func-order-plane];

-- The ops portal: the same steps for its own identity. It reads the ops views only, never dbo.
DECLARE @portalSid varbinary(16) = CAST(CAST('$(OpsPortalClientId)' AS uniqueidentifier) AS varbinary(16));

IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'app-ops-portal' AND sid <> @portalSid)
BEGIN
    DROP USER [app-ops-portal];
END;

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'app-ops-portal')
BEGIN
    DECLARE @createPortal nvarchar(200) =
        N'CREATE USER [app-ops-portal] WITH SID = ' + CONVERT(nvarchar(34), @portalSid, 1) + N', TYPE = E;';
    EXEC (@createPortal);
END;

GRANT SELECT ON SCHEMA::ops TO [app-ops-portal];   -- no access to dbo at all
