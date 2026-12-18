-- psql variables come from files via stdin during initdb. No LOGIN role besides
-- postgres owns the database or receives inherited roles or access to files.
\set ON_ERROR_STOP on
BEGIN;
SET LOCAL password_encryption = 'scram-sha-256';
CREATE ROLE migrator LOGIN PASSWORD :'migrator';
CREATE ROLE dayapp LOGIN PASSWORD :'dayapp';
CREATE ROLE daybackup LOGIN PASSWORD :'daybackup';
REVOKE ALL ON DATABASE daybyday FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT CONNECT ON DATABASE daybyday TO dayapp, daybackup;
GRANT CONNECT, CREATE ON DATABASE daybyday TO migrator;
ALTER ROLE dayapp SET statement_timeout = '30s';
ALTER ROLE daybackup SET statement_timeout = '30min';
COMMIT;
