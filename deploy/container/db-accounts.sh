#!/bin/bash
# The accounts of the cabinet in the trial's PostgreSQL, as docs/DEPLOYMENT.md has them ("Облікові записи PostgreSQL"): the
# master's owner without any power, the administration account with CREATEDB and CREATEROLE, neither a superuser. The
# image of PostgreSQL runs this once, while it makes an empty data folder. psql reads the passwords from the secrets
# itself, so they stand in no command line, and the statements that carry them are kept out of the server's log.
#
# No "set" here: where the file is not executable, the image's script reads it into itself. psql's result is the script's.

psql -v ON_ERROR_STOP=1 --no-psqlrc --no-password --username "$POSTGRES_USER" --dbname postgres <<'SQL'
\set owner_password `cat /run/secrets/db_owner_password`
\set admin_password `cat /run/secrets/db_admin_password`
SET log_statement = 'none';
SET log_min_error_statement = 'panic';
SET log_min_duration_statement = -1;
SET password_encryption = 'scram-sha-256';
CREATE ROLE odc LOGIN PASSWORD :'owner_password';
CREATE ROLE odc_admin LOGIN CREATEDB CREATEROLE PASSWORD :'admin_password';
CREATE DATABASE odc OWNER odc TEMPLATE template0;
SQL
