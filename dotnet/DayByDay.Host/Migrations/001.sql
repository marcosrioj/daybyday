CREATE SCHEMA security;
CREATE SCHEMA planning;
CREATE SCHEMA automation;
CREATE SCHEMA operations;
CREATE TABLE security.migrations(version integer PRIMARY KEY);
CREATE TABLE planning.migrations(version integer PRIMARY KEY);
CREATE TABLE automation.migrations(version integer PRIMARY KEY);
CREATE TABLE operations.migrations(version integer PRIMARY KEY);
INSERT INTO security.migrations VALUES(1);
INSERT INTO planning.migrations VALUES(1);
INSERT INTO automation.migrations VALUES(1);
INSERT INTO operations.migrations VALUES(1);

CREATE TABLE security.owner(singleton bool PRIMARY KEY DEFAULT true CHECK(singleton), envelope bytea NOT NULL);
CREATE TABLE security.muse(singleton bool PRIMARY KEY DEFAULT true CHECK(singleton), grant_data bytea NOT NULL);
CREATE TABLE security.audit(id uuid PRIMARY KEY DEFAULT gen_random_uuid(), occurred_utc timestamptz DEFAULT now(),
    scope text NOT NULL, outcome text NOT NULL, correlation uuid NOT NULL);
CREATE INDEX audit_time ON security.audit(occurred_utc);
CREATE TABLE planning.items(id uuid PRIMARY KEY, version int NOT NULL CHECK(version>0), payload bytea NOT NULL, created_utc timestamptz NOT NULL);
CREATE INDEX item_page ON planning.items(created_utc DESC,id);
CREATE TABLE planning.history(id uuid REFERENCES planning.items ON DELETE CASCADE, version int, payload bytea NOT NULL, PRIMARY KEY(id,version));
CREATE TABLE planning.outbox(id uuid PRIMARY KEY, item_id uuid REFERENCES planning.items ON DELETE CASCADE, created_utc timestamptz DEFAULT now());
CREATE TABLE automation.routines(id uuid PRIMARY KEY, version integer NOT NULL CHECK(version>0), definition bytea NOT NULL, snapshot bytea NOT NULL);
CREATE TABLE automation.runs(id uuid PRIMARY KEY, routine_id uuid NOT NULL REFERENCES automation.routines,
 scheduled_utc timestamptz NOT NULL, finished_utc timestamptz, status text NOT NULL, ticket bytea NOT NULL, result bytea,
 UNIQUE(routine_id,scheduled_utc));
CREATE INDEX run_page ON automation.runs(scheduled_utc DESC,id);
CREATE INDEX pending_runs ON automation.runs(status,scheduled_utc);
CREATE TABLE operations.locks(id uuid DEFAULT gen_random_uuid() PRIMARY KEY);
CREATE TABLE operations.backups(id uuid PRIMARY KEY, requested_utc timestamptz NOT NULL DEFAULT now(),
 status text NOT NULL DEFAULT 'queued' CHECK(status IN('queued','running','completed','failed')),
 completed_utc timestamptz, size_bytes bigint, error text);
CREATE INDEX backup_page ON operations.backups(requested_utc DESC,id);

GRANT USAGE ON SCHEMA security,planning,automation,operations TO dayapp,daybackup;
GRANT SELECT ON ALL TABLES IN SCHEMA security,planning,automation,operations TO daybackup;
GRANT INSERT,UPDATE ON operations.backups TO daybackup;
GRANT SELECT,INSERT,UPDATE ON security.owner,security.muse,planning.items,automation.routines,automation.runs TO dayapp;
GRANT INSERT ON security.audit TO dayapp;
GRANT SELECT,INSERT ON planning.history TO dayapp;
GRANT SELECT,INSERT,DELETE ON planning.outbox TO dayapp;
GRANT SELECT,DELETE ON operations.locks TO dayapp;
GRANT SELECT,INSERT(id) ON operations.backups TO dayapp;
