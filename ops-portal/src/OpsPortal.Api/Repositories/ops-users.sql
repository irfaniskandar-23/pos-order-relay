-- The ops portal's database user and its grants, from the data model's ops script
-- (docs/architecture/data-model.md, Databases).
-- Run by the deploy as the server's Entra admin, after the ops migration bundle (ADR-0026 §3).
-- Safe to run again: every deploy runs it.
-- Variable: OpsPortalClientId, the client ID of the portal's user-assigned identity.

SET NOCOUNT ON;

-- An Entra principal's SID is its client ID as binary(16), as in relay-users.sql.
DECLARE @sid varbinary(16) = CAST(CAST('$(OpsPortalClientId)' AS uniqueidentifier) AS varbinary(16));

-- A rebuilt identity gets a new client ID: the old user would then belong to nobody.
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'app-ops-portal' AND sid <> @sid)
BEGIN
    DROP USER [app-ops-portal];
END;

-- WITH SID needs a constant, so the statement is built here. TYPE = E: a user or an application.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'app-ops-portal')
BEGIN
    DECLARE @create nvarchar(200) =
        N'CREATE USER [app-ops-portal] WITH SID = ' + CONVERT(nvarchar(34), @sid, 1) + N', TYPE = E;';
    EXEC (@create);
END;

GRANT SELECT, INSERT ON dbo.AuditEntries TO [app-ops-portal];   -- no UPDATE or DELETE: entries can't be changed
GRANT SELECT, INSERT ON dbo.AssistantConversations TO [app-ops-portal];
GRANT UPDATE ON dbo.AssistantConversations (UpdatedAt) TO [app-ops-portal];
GRANT SELECT, INSERT ON dbo.AssistantTurns TO [app-ops-portal];
