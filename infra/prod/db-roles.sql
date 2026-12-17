-- Run by deploy.sh after the migrations, as the database owner. Idempotent.
-- The API runs as scentia_app: data access in the module schemas only, no schema changes, no other databases.
-- psql variable: app_password
SELECT format('CREATE ROLE scentia_app LOGIN PASSWORD %L', :'app_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'scentia_app')
\gexec
SELECT format('ALTER ROLE scentia_app PASSWORD %L', :'app_password') \gexec

REVOKE ALL ON DATABASE scentia FROM PUBLIC;
GRANT CONNECT ON DATABASE scentia TO scentia_app;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

DO $$
DECLARE s text;
BEGIN
  FOR s IN SELECT schema_name FROM information_schema.schemata
           WHERE schema_name IN ('identity', 'catalog', 'library', 'billing', 'referrals', 'admin') LOOP
    EXECUTE format('GRANT USAGE ON SCHEMA %I TO scentia_app', s);
    EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO scentia_app', s);
    EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO scentia_app', s);
    EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE scentia IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO scentia_app', s);
    EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE scentia IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO scentia_app', s);
  END LOOP;
END $$;

-- The append-only admin audit log: the app may add rows but never change or delete them.
REVOKE UPDATE, DELETE ON admin.actions FROM scentia_app;
