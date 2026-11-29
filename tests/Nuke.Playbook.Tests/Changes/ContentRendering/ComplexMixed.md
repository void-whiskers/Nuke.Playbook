Migrated the database schema.

1. Added the `Orders.Status` column
2. Backfilled existing rows with a default status
3. Added an index on `Orders.Status`

Run the following to apply the migration manually if needed:

```bash
dotnet run --project Migrator -- apply
```

No manual steps are required for production deployments since this runs automatically during release.
