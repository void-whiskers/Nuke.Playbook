using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Nuke.Playbook.BuildTest.Data.Postgres.Context.Models;

namespace Nuke.Playbook.BuildTest.Data.Postgres.Context;

public partial class MyContext : DbContext
{
    public MyContext(DbContextOptions<MyContext> options)
        : base(options)
    {
    }

    public virtual DbSet<AccessPolicy> AccessPolicy { get; set; }

    public virtual DbSet<ActionLog> ActionLog { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("DatabaseVerification", "plpgsql_check");

        modelBuilder.Entity<AccessPolicy>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("AccessPolicy_pkey");

            entity.ToTable("AccessPolicy", "demo");

            entity.Property(e => e.Active).HasDefaultValue(true);
            entity.Property(e => e.AddedDate)
                .HasDefaultValueSql("(now() AT TIME ZONE 'utc'::text)")
                .HasColumnType("timestamp without time zone");
            entity.Property(e => e.Email).HasMaxLength(255);
            entity.Property(e => e.Name).HasMaxLength(50);
            entity.Property(e => e.PrimaryKey).HasMaxLength(50);
            entity.Property(e => e.SecondaryKey).HasMaxLength(50);
            entity.Property(e => e.Tag).HasMaxLength(50);
            entity.Property(e => e.UpdatedDate)
                .HasDefaultValueSql("(now() AT TIME ZONE 'utc'::text)")
                .HasColumnType("timestamp without time zone");
        });

        modelBuilder.Entity<ActionLog>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("ActionLog_pkey");

            entity.ToTable("ActionLog", "demo");

            entity.Property(e => e.Action).HasMaxLength(255);
            entity.Property(e => e.AddedDate)
                .HasDefaultValueSql("(now() AT TIME ZONE 'utc'::text)")
                .HasColumnType("timestamp without time zone");
            entity.Property(e => e.Duration).HasPrecision(21, 7);
            entity.Property(e => e.Email).HasMaxLength(255);
            entity.Property(e => e.UpdatedDate)
                .HasDefaultValueSql("(now() AT TIME ZONE 'utc'::text)")
                .HasColumnType("timestamp without time zone");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
