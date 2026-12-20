\set ON_ERROR_STOP on
BEGIN;
SELECT pg_catalog.pg_advisory_xact_lock(7443001);
-- Preserve retired records on upgrades and dump restores, without runtime access.
DO $$
BEGIN
    IF pg_catalog.to_regnamespace('automation') IS NOT NULL THEN
        REVOKE ALL ON ALL TABLES IN SCHEMA automation FROM dayapp;
        REVOKE ALL ON SCHEMA automation FROM dayapp;
    END IF;
END
$$;
GRANT USAGE ON SCHEMA security, knowledge TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (question, answer, version, updated_utc, source)
    ON knowledge.questions TO dayapp;
GRANT SELECT, INSERT, DELETE ON knowledge.tags, knowledge.question_tags TO dayapp;
GRANT UPDATE (name) ON knowledge.tags TO dayapp;
GRANT SELECT, INSERT, UPDATE (status, outcome, finished_utc, target, interaction_id, changes_json)
    ON security.activity TO dayapp;
-- A confirmed Settings restore replaces local records in one transaction.
GRANT DELETE ON security.activity TO dayapp;
COMMIT;
