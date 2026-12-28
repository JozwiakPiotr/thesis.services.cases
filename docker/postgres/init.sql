SELECT format('CREATE DATABASE %I', 'cases')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'cases')
\gexec

SELECT format('CREATE DATABASE %I', 'payments')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'payments')
\gexec

