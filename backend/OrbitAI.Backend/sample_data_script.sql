-- Get all tables in hangfire schema
\echo '=== HANGFIRE SCHEMA TABLES ==='
SELECT table_name FROM information_schema.tables WHERE table_schema = 'hangfire' ORDER BY table_name;

-- Get all tables in public schema  
\echo '=== PUBLIC SCHEMA TABLES ==='
SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' ORDER BY table_name;

-- Get column information for all tables
\echo '=== TABLE STRUCTURES ==='
SELECT 
    table_schema,
    table_name, 
    column_name, 
    data_type, 
    is_nullable,
    column_default
FROM information_schema.columns 
WHERE table_schema IN ('hangfire', 'public') 
ORDER BY table_schema, table_name, ordinal_position;

-- Sample data from hangfire tables (you'll need to uncomment and adjust based on actual table names)
-- \echo '=== SAMPLE DATA FROM HANGFIRE TABLES ==='
-- SELECT 'hangfire.job' as table_name; SELECT * FROM hangfire.job LIMIT 5;
-- SELECT 'hangfire.state' as table_name; SELECT * FROM hangfire.state LIMIT 5;

-- Sample data from public tables (you'll need to uncomment and adjust based on actual table names)  
-- \echo '=== SAMPLE DATA FROM PUBLIC TABLES ==='
-- SELECT 'public.users' as table_name; SELECT * FROM public.users LIMIT 5;
-- SELECT 'public.products' as table_name; SELECT * FROM public.products LIMIT 5;