#### Release Notes

> [#789 Sample issue](https://github.com/example/repo/issues/789)
> - Migrated the database schema.
>   - Added the `Orders.Status` column
>   - Backfilled existing rows with a default status
>   - Added an index on `Orders.Status`
> - Run the following to apply the migration manually if needed:
> ```bash
> dotnet run --project Migrator -- apply
> ```
> - No manual steps are required for production deployments since this runs automatically during release.