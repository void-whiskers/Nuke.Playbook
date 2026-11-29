using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Nuke.Playbook.BuildTest.Data.SqlServer.Context.Models;

namespace Nuke.Playbook.BuildTest.Data.SqlServer.Context;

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
        modelBuilder.Entity<AccessPolicy>(entity =>
        {
            entity.ToTable("AccessPolicy", "demo");

            entity.HasIndex(e => e.Email, "IX_AccessPolicy_Email_inc_AddedDate_UpdatedDate");

            entity.Property(e => e.Active).HasDefaultValue(true, "DF_AccessPolicy_Active");
            entity.Property(e => e.AddedDate).HasDefaultValueSql("(getutcdate())", "DF_AccessPolicy_AddedDate");
            entity.Property(e => e.Email)
                .HasMaxLength(255)
                .IsUnicode(false);
            entity.Property(e => e.Name)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.PrimaryKey)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.SecondaryKey)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Tag)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.UpdatedDate).HasDefaultValueSql("(getutcdate())", "DF_AccessPolicy_UpdatedDate");
        });

        modelBuilder.Entity<ActionLog>(entity =>
        {
            entity.ToTable("ActionLog", "demo");

            entity.Property(e => e.Action)
                .HasMaxLength(255)
                .IsUnicode(false);
            entity.Property(e => e.AddedDate).HasDefaultValueSql("(getutcdate())", "DF_ActionLog_AddedDate");
            entity.Property(e => e.Duration).HasColumnType("decimal(21, 7)");
            entity.Property(e => e.Email).HasMaxLength(255);
            entity.Property(e => e.Text).IsUnicode(false);
            entity.Property(e => e.UpdatedDate).HasDefaultValueSql("(getutcdate())", "DF_ActionLog_UpdatedDate");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
