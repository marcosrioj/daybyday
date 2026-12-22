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
GRANT USAGE ON SCHEMA security, knowledge, planning TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (question, answer, version, updated_utc, source)
    ON knowledge.questions TO dayapp;
GRANT SELECT, INSERT, DELETE ON knowledge.tags, knowledge.question_tags TO dayapp;
GRANT UPDATE (name) ON knowledge.tags TO dayapp;
-- Question history is append-only, except that an undo marks the step it reversed.
GRANT SELECT, INSERT, DELETE, UPDATE (undone_utc) ON knowledge.question_versions TO dayapp;
GRANT SELECT, INSERT, UPDATE (status, outcome, finished_utc, target, interaction_id, changes_json)
    ON security.activity TO dayapp;
-- A confirmed Settings restore replaces local records in one transaction.
GRANT DELETE ON security.activity TO dayapp;
-- The OAuth server keeps only hashes of codes and tokens. A client, a grant and its scopes never change in place.
GRANT SELECT, INSERT, DELETE, UPDATE (last_used_utc) ON security.oauth_clients TO dayapp;
GRANT SELECT, INSERT, DELETE ON security.oauth_requests, security.oauth_audit TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (last_used_utc, revoked_utc) ON security.oauth_grants TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (used_utc) ON security.oauth_codes, security.oauth_tokens TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (google_subject, email, last_seen_utc, disabled_utc) ON security.users TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (payload, updated_utc) ON security.google_grants TO dayapp;
-- The small private documents that used to be files (Gmail state, notifications, the owner's MCP key hash), and the
-- MCP create results kept for 24 hours. A row's owner, name and key never change.
GRANT SELECT, INSERT, DELETE, UPDATE (content, updated_utc) ON security.user_documents TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (result) ON security.mcp_idempotency TO dayapp;
-- The owner's Admin settings: one row for each variable that replaces its environment variable. Only the value changes.
GRANT SELECT, INSERT, DELETE, UPDATE (value, updated_utc, updated_by) ON security.variables TO dayapp;
-- Tasks, events and their lists live in the planning schema. IDs, owners and creation times never change.
GRANT SELECT, INSERT, DELETE, UPDATE (title, position, version, updated_utc, deleted_utc, google_id,
    google_etag, sync_state, last_synced_utc) ON planning.task_lists TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (list_id, parent_id, title, description, due_date, deadline, completed,
    completed_utc, position, priority, estimate_minutes, reminders_json, recurrence_rule, read_only, links_json,
    web_link, source, version, updated_utc, deleted_utc, google_id, google_etag, sync_state, last_synced_utc, push_truncated)
    ON planning.tasks TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (natural_key, text, checked, checked_utc, position, version, updated_utc)
    ON planning.task_items TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (title, zone, is_primary, version, updated_utc, deleted_utc, google_id,
    google_etag, sync_state, last_synced_utc) ON planning.calendars TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (calendar_id, title, description, location, start_utc, end_utc, start_date,
    end_date, zone, recurrence_rule, series_id, original_start_utc, original_start_date, cancelled, visibility,
    transparency, color_id, reminder_mode, reminders_json, attendees_json, meeting_link, web_link, completed,
    read_only, source, version, updated_utc, deleted_utc, google_id, google_etag, sync_state, last_synced_utc, push_truncated)
    ON planning.events TO dayapp;
-- An attachment's bytes live in the object store. Only a row written before the store existed changes in place, when an
-- owner moves its bytes there (storage_key set, content cleared).
GRANT SELECT, INSERT, DELETE, UPDATE (storage_key, content) ON planning.attachments TO dayapp;
-- History is append-only, except that an undo marks the step it reversed.
GRANT SELECT, INSERT, UPDATE (undone_utc) ON planning.record_versions TO dayapp;
GRANT DELETE ON planning.record_versions TO dayapp;
-- The optional Google sync keeps its retry state, cursors and watch channels here. None of it is archived.
GRANT SELECT, INSERT, DELETE, UPDATE (state, attempts, next_attempt_utc, last_error, remote_json, updated_utc)
    ON planning.sync_queue TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (value, updated_utc) ON planning.sync_cursors TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (resource_id, expires_utc) ON planning.sync_channels TO dayapp;
COMMIT;
