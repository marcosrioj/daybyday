\set ON_ERROR_STOP on
BEGIN;
SELECT pg_catalog.pg_advisory_xact_lock(7443001);
GRANT USAGE ON SCHEMA security, automation, knowledge TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (question, answer, version, updated_utc, source)
    ON knowledge.questions TO dayapp;
GRANT SELECT, INSERT, DELETE ON knowledge.tags, knowledge.question_tags TO dayapp;
GRANT SELECT, INSERT, UPDATE ON automation.routines, automation.runs TO dayapp;
GRANT SELECT, INSERT, UPDATE (status, outcome, finished_utc, target, interaction_id, changes_json)
    ON security.activity TO dayapp;
-- A confirmed Settings restore replaces local records in one transaction.
GRANT DELETE ON automation.runs, automation.routines, security.activity TO dayapp;
COMMIT;
