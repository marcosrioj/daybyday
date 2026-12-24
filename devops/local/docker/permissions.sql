\set ON_ERROR_STOP on
BEGIN;
SELECT pg_catalog.pg_advisory_xact_lock(7443001);
GRANT USAGE ON SCHEMA security, knowledge, planning TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (question, answer, digest, version, updated_utc, source, agent)
    ON knowledge.questions TO dayapp;
GRANT SELECT, INSERT, DELETE ON knowledge.tags, knowledge.question_tags TO dayapp;
GRANT UPDATE (name) ON knowledge.tags TO dayapp;
-- Question history is append-only, except that an undo marks the step it reversed and a new key of the user encrypts its
-- text again. The same is true of the detail of an activity entry.
GRANT SELECT, INSERT, DELETE, UPDATE (undone_utc, before_json, after_json) ON knowledge.question_versions TO dayapp;
GRANT SELECT, INSERT, UPDATE (status, outcome, finished_utc, target, interaction_id, detail, changes_json)
    ON security.activity TO dayapp;
-- A confirmed Settings restore replaces local records in one transaction.
GRANT DELETE ON security.activity TO dayapp;
-- The OAuth server keeps only hashes of codes and tokens. A client, a grant and its scopes never change in place.
GRANT SELECT, INSERT, DELETE, UPDATE (last_used_utc) ON security.oauth_clients TO dayapp;
GRANT SELECT, INSERT, DELETE ON security.oauth_requests, security.oauth_audit TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (last_used_utc, revoked_utc, central_memory, central_memory_asked_utc)
    ON security.oauth_grants TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (used_utc) ON security.oauth_codes, security.oauth_tokens TO dayapp;
-- The key of a user is stored encrypted with the host's key, which no role of the database has.
GRANT SELECT, INSERT, DELETE, UPDATE (email, role, last_seen_utc, disabled_utc, encryption_key, key_changed_utc)
    ON security.users TO dayapp;
-- How each user signs in, and the provider accounts they connected, with the grants sealed by the host's key.
GRANT SELECT, INSERT, DELETE ON security.user_identities TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (subject, email, payload, updated_utc) ON security.integrations TO dayapp;
-- Each user's small private documents (mail settings and position, notifications), and the MCP create results kept for
-- 24 hours. A row's user, name and key never change.
GRANT SELECT, INSERT, DELETE, UPDATE (content, updated_utc) ON security.user_documents TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (result) ON security.mcp_idempotency TO dayapp;
-- The Admin settings: one row for each variable that replaces its environment variable. Only the value changes.
GRANT SELECT, INSERT, DELETE, UPDATE (value, updated_utc, updated_by) ON security.variables TO dayapp;
-- Tasks, events and their lists live in the planning schema. IDs, users and creation times never change.
GRANT SELECT, INSERT, DELETE, UPDATE (title, position, version, updated_utc, deleted_utc, provider,
    external_id, external_etag, sync_state, last_synced_utc) ON planning.task_lists TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (list_id, parent_id, title, description, due_date, deadline, completed,
    completed_utc, position, priority, estimate_minutes, reminders_json, recurrence_rule, read_only, links_json,
    web_link, source, version, updated_utc, deleted_utc, provider, external_id, external_etag, sync_state, last_synced_utc, push_truncated)
    ON planning.tasks TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (natural_key, text, checked, checked_utc, position, version, updated_utc)
    ON planning.task_items TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (title, zone, is_primary, version, updated_utc, deleted_utc, provider,
    external_id, external_etag, sync_state, last_synced_utc) ON planning.calendars TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (calendar_id, title, description, location, start_utc, end_utc, start_date,
    end_date, zone, recurrence_rule, series_id, original_start_utc, original_start_date, cancelled, visibility,
    transparency, color_id, reminder_mode, reminders_json, attendees_json, meeting_link, web_link, completed,
    read_only, source, version, updated_utc, deleted_utc, provider, external_id, external_etag, sync_state, last_synced_utc, push_truncated)
    ON planning.events TO dayapp;
-- An attachment's bytes live in the object store. Its row never changes.
GRANT SELECT, INSERT, DELETE ON planning.attachments TO dayapp;
-- History is append-only, except that an undo marks the step it reversed.
GRANT SELECT, INSERT, DELETE, UPDATE (undone_utc) ON planning.record_versions TO dayapp;
-- The sync keeps its retry state, cursors and watch channels here.
GRANT SELECT, INSERT, DELETE, UPDATE (state, attempts, next_attempt_utc, last_error, remote_json, updated_utc)
    ON planning.sync_queue TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (value, updated_utc) ON planning.sync_cursors TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (resource_id, expires_utc) ON planning.sync_channels TO dayapp;
COMMIT;
