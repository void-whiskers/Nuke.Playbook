IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'demo')
    EXEC('CREATE SCHEMA demo');
