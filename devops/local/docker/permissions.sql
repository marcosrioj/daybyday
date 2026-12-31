\set ON_ERROR_STOP on
BEGIN;
SELECT pg_catalog.pg_advisory_xact_lock(7443001);
GRANT USAGE ON SCHEMA security, memory, planning, messages TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (question, answer, digest, version, updated_utc, source, agent)
    ON memory.questions TO dayapp;
GRANT SELECT, INSERT, DELETE ON memory.tags, memory.question_tags TO dayapp;
GRANT UPDATE (name) ON memory.tags TO dayapp;
-- Question history is append-only, except that an undo marks the step it reversed and a new key of the user encrypts its
-- text again. The same is true of the detail of an activity entry.
GRANT SELECT, INSERT, DELETE, UPDATE (undone_utc, before_json, after_json) ON memory.question_versions TO dayapp;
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
-- Each user's small private documents, and the MCP create results kept for 24 hours. A row's user, name and key never change.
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
-- Messages of every channel. Texts, names and addresses are encrypted with the key of their user, and a digest finds an
-- address. Whom a row belongs to never changes: its user, channel, account and recipient.
GRANT SELECT, INSERT, DELETE, UPDATE (number, sender_name, zone, quiet_from, quiet_to, day_minute, lead_minutes,
    reminders, commands, forwarding, previews, paused_utc, revoked_utc, version, updated_utc)
    ON messages.phones TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (number, reference, state, checks, sends, sent_utc, expires_utc, finished_utc)
    ON messages.verifications TO dayapp;
-- A mailbox that a user connected: whether its content is kept, and how far it was read.
GRANT SELECT, INSERT, DELETE, UPDATE (kept_utc, kept_notice, watched_until_utc, position, check_utc, checked_utc,
    checked, skipped, ignored, created, failed, error, disconnected_utc, version, updated_utc)
    ON messages.mailboxes TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (since_utc, until_utc, state, phase, cursor, found, saved, known, skipped,
    missing, linked, failures, error, next_utc, version, updated_utc, finished_utc) ON messages.imports TO dayapp;
-- What OpenAI may do in each scope and how long unlinked arrivals stay.
GRANT SELECT, INSERT, DELETE, UPDATE (replies, matching, confirmations, actions, relay, sorting, creation, linking,
    suggestions, notices, unlinked_keep_days, task_list_id, zone, paused_utc, allowed_utc, allowed_notice, version, updated_utc)
    ON messages.preferences TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (name, address, digest, language, removed_utc, blocked_utc, version, updated_utc)
    ON messages.participants TO dayapp;
-- A consent and its withdrawal are rows of their own. A new key of the user encrypts the evidence again.
GRANT SELECT, INSERT, DELETE, UPDATE (evidence) ON messages.consents TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (kind, thread_id, item_kind, item_id, title, start_utc, item_date, facts, state,
    confirmed_utc, introduced_utc, needs_review, unread, expires_utc, last_utc, version, updated_utc)
    ON messages.conversations TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (told_utc, confirmed_utc) ON messages.members TO dayapp;
-- A task or event is linked to a conversation or not. A link never changes.
GRANT SELECT, INSERT, DELETE ON messages.links TO dayapp;
-- A message that arrives is saved first and finds its conversation next.
GRANT SELECT, INSERT, DELETE, UPDATE (conversation_id, participant_id, leg, kind, body, include_title, state, reason,
    segments, currency, estimate_micros, price_micros, agent, needs_review, effect, item_kind, item_id, proposal,
    version, created_utc, updated_utc, reprocessed_sort_utc, accepted_utc, delivered_utc) ON messages.messages TO dayapp;
-- What an email has besides. A draft changes until it goes out, and its mailbox can move, mark and delete a message.
GRANT SELECT, INSERT, DELETE, UPDATE (external_id, thread_id, draft_id, header_id, header_digest, reference_ids,
    subject, sender, sender_digest, reply_to, to_list, cc_list, bcc_list, nature, verified, kept, shortened, seen,
    starred, inbox, spam, trashed, flagged_utc, missing_utc, content_key, content_digest, content_secret)
    ON messages.emails TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (name) ON messages.attachments TO dayapp;
-- What each step came to for a message.
GRANT SELECT, INSERT, DELETE, UPDATE (status, actor, agent, reason, item_kind, item_id, prompt, finished_utc)
    ON messages.outcomes TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (message_id, read_utc) ON messages.notifications TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (mailbox_id, lead_minutes, state, reason, round, due_utc, announced_utc,
    snoozed_utc, message_id, check_utc, version, updated_utc) ON messages.reminders TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (recipient, state, not_before_utc, attempts, claim_id, claimed_until_utc)
    ON messages.dispatches TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (external_id, status, error_code, conflicted, settled, checks, next_check_utc,
    updated_utc) ON messages.attempts TO dayapp;
GRANT SELECT, INSERT, DELETE ON messages.transitions TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (payload, state, outcome, reason, attempts, next_attempt_utc, finished_utc)
    ON messages.receipts TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (suspended_utc, ended_utc) ON messages.assignments TO dayapp;
GRANT SELECT, INSERT, DELETE, UPDATE (count) ON messages.counters TO dayapp;
-- These rows name no user. Service numbers, opt-outs, first contacts and costs are never deleted.
GRANT SELECT, INSERT, UPDATE (label, status, generation, quarantine_until_utc, registration, registration_reference,
    registration_checked_utc, opt_out_ready, opt_out_checked_utc, last_inbound_utc, last_status_utc, version,
    updated_utc) ON messages.lines TO dayapp;
GRANT SELECT, INSERT, UPDATE (lifted_utc) ON messages.suppressions TO dayapp;
GRANT SELECT, INSERT ON messages.contacts TO dayapp;
GRANT SELECT, INSERT, UPDATE (units, estimated_micros, settled_micros, actual_micros) ON messages.usage TO dayapp;
GRANT SELECT, INSERT, UPDATE (identity, held_utc, inbound_checked_utc, updated_utc) ON messages.installation TO dayapp;
COMMIT;
