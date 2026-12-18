-- Run as the schema owner after all four EF migrations have completed.
\set ON_ERROR_STOP on
BEGIN;
SELECT pg_catalog.pg_advisory_xact_lock(7443001);

GRANT USAGE ON SCHEMA security, planning, automation, operations TO dayapp, daybackup;
-- pg_dump needs read access even to tables whose data is excluded from the archive.
GRANT SELECT ON ALL TABLES IN SCHEMA security, planning, automation, operations TO daybackup;
GRANT INSERT, UPDATE ON operations.backups TO daybackup;
GRANT SELECT, INSERT, UPDATE ON security.owner, security.mcp_grants, planning.items,
    automation.routines, automation.runs TO dayapp;
GRANT INSERT ON security.audit TO dayapp;
GRANT SELECT, INSERT ON planning.history TO dayapp;
GRANT SELECT, INSERT, DELETE ON planning.outbox TO dayapp;
GRANT SELECT, DELETE ON operations.locks TO dayapp;
GRANT SELECT, INSERT (id) ON operations.backups TO dayapp;

-- The EF caller tests for a row and holds these locks until its transaction ends.
CREATE OR REPLACE FUNCTION security.lock_for_rotation()
RETURNS SETOF boolean
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog
AS $$
BEGIN
    LOCK TABLE security.owner, security.mcp_grants, planning.items, planning.history,
        automation.routines, automation.runs IN ACCESS EXCLUSIVE MODE NOWAIT;
    IF EXISTS (SELECT FROM pg_catalog.pg_stat_activity
               WHERE datname = current_database() AND usename = 'dayapp') THEN
        RAISE EXCEPTION 'Key rotation requires an offline installation.' USING ERRCODE = '55000';
    END IF;
    RETURN NEXT true;
END;
$$;
REVOKE ALL ON FUNCTION security.lock_for_rotation() FROM PUBLIC;
COMMIT;
