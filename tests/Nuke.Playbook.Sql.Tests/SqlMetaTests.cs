using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Sql.Action;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.TestHelpers;
using Xunit;

namespace Nuke.Playbook.Sql.Tests;

public class SqlMetaTests
{
    private static SqlComponent Component(MetaHarness h, params Dialect[] engines) =>
        new(h.ImageResolver, new FakeEngines(engines.Length == 0 ? [Dialect.MsSql, Dialect.Postgres] : engines));

    private static MetaHarness DatabaseRepo() => new MetaHarness().Fixture("Meta/Sql/Database");

    private static MetaHarness DatabaseWith(string toml) => DatabaseRepo().With("src/Db/build.toml", toml);

    [Fact]
    public void ADatabase_BecomesAnApplicationImageAndAVerification()
    {
        var h = DatabaseRepo();

        var outcome = h.ParseOne("src/Db", Component(h));

        outcome.HasErrors.Should().BeFalse();
        var image = outcome.Only<ApplicationImage>();
        image.Name.Should().Be("db");
        image.LocalBase.Should().Be("grate-base");
        var verification = outcome.Only<GrateDatabaseVerification>();
        verification.Dialect.Should().Be(Dialect.Postgres);
        verification.Schemas.Should().Equal("demo", "audit");
        verification.IgnoredObjects.Should().Equal("x");
        verification.VerificationTagName.Should().Be("previous");
        verification.LocalBase.Should().Be("grate-base");
    }

    [Fact]
    public void ADatabaseImage_IsTaggedCurrentSchemaOnPromotionAfterItsOwnTags()
    {
        var h = DatabaseRepo().Edit("src/Db/build.toml", t => t.Replace("[docker]\n", "[docker]\ntags = ['stable']\n", StringComparison.Ordinal));

        var image = h.ParseOne("src/Db", Component(h)).Only<ApplicationImage>();

        image.Tags.Should().Equal("stable", "current-schema");
    }

    [Fact]
    public void ADatabaseThatListsCurrentSchemaItself_IsTaggedOnce()
    {
        var h = DatabaseRepo().Edit("src/Db/build.toml", t => t.Replace("[docker]\n", "[docker]\ntags = ['current-schema']\n", StringComparison.Ordinal));

        var image = h.ParseOne("src/Db", Component(h)).Only<ApplicationImage>();

        image.Tags.Should().Equal("current-schema");
    }

    [Fact]
    public void TheVerificationTag_DefaultsToLatest_AndSchemasToNone()
    {
        var h = DatabaseWith("[package]\ncontents = 'GrateDatabase'\n[sql]\ndialect = 'mssql'\n[docker]\n");

        var verification = h.ParseOne("src/Db", Component(h)).Only<GrateDatabaseVerification>();

        verification.Dialect.Should().Be(Dialect.MsSql);
        verification.VerificationTagName.Should().Be("latest");
        verification.Schemas.Should().BeEmpty();
        verification.IgnoredObjects.Should().BeEmpty();
    }

    [Fact]
    public void ADatabaseWithoutADialect_IsAnErrorListingTheDialects()
    {
        var h = DatabaseRepo().Edit("src/Db/build.toml", t => t.Replace("dialect = 'postgres'\n", string.Empty, StringComparison.Ordinal));

        var outcome = h.ParseOne("src/Db", Component(h));

        outcome.Errors.Should().ContainSingle().Which.Should().StartWith("[sql] dialect is required").And.Contain("MsSql, Postgres");
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void ADialectNoEngineIsRegisteredFor_IsAnError()
    {
        var h = DatabaseRepo();

        var outcome = h.ParseOne("src/Db", Component(h, Dialect.MsSql));

        outcome.Errors.Should().Equal("[sql] dialect 'Postgres' does not have an engine registered, ensure you have included it on your build definition");
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void ADatabaseWithoutADockerfile_IsAnError()
    {
        var h = DatabaseRepo().Without("src/Db/db.dockerfile");

        h.ParseOne("src/Db", Component(h)).Errors.Should().Equal("Unable to locate a docker image for this sql project");
    }

    [Fact]
    public void ADatabaseWithSeveralDockerfiles_IsAnError()
    {
        var h = DatabaseRepo().With("src/Db/other.dockerfile", "FROM scratch");

        h.ParseOne("src/Db", Component(h)).Errors.Should().Equal("Multiple docker images found for this sql project");
    }

    [Fact]
    public void ADatabaseWithoutADockerTable_IsAnError()
    {
        // a database is an image that gets built, migrated and verified - without a [docker] table there is nothing to do
        var h = DatabaseRepo().Edit("src/Db/build.toml", t => t[..t.IndexOf("[docker]", StringComparison.Ordinal)]);

        var outcome = h.ParseOne("src/Db", Component(h));

        outcome.Errors.Should().Equal("[sql] needs a [docker] table: a database is built, migrated and verified as a docker image");
        outcome.Actions.Should().BeEmpty();
    }

    [Fact]
    public void AMetaFileWithoutASqlTable_IsNotADatabase()
    {
        var h = DatabaseRepo().Edit("src/Db/build.toml", t => t[..t.IndexOf("[sql]", StringComparison.Ordinal)] + t[t.IndexOf("[docker]", StringComparison.Ordinal)..]);

        h.ParseOne("src/Db", Component(h)).Actions.Should().BeEmpty();
    }

    private sealed class FakeEngines : ISqlEngineRegistry
    {
        private readonly HashSet<Dialect> _engines;

        public FakeEngines(IEnumerable<Dialect> engines)
        {
            this._engines = engines.ToHashSet();
        }

        public bool HasEngine(Dialect dialect) => this._engines.Contains(dialect);

        public IDatabaseEngine GetEngine(Dialect dialect) => throw new NotSupportedException();
    }
}
