#pragma warning disable MA0048 // File name must match type name: a set: the small unit-test classes for the sql plugin's support types, grouped by topic
using System;
using System.Linq;
using AwesomeAssertions;
using NSubstitute;
using Nuke.Playbook.Sql.Engine;
using Nuke.Playbook.Sql.Engine.Internal;
using Nuke.Playbook.Sql.TestContainers;
using Xunit;

namespace Nuke.Playbook.Sql.Tests;

public class SqlPasswordGeneratorTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(128)]
    public void GeneratePassword_HasTheRequestedLengthAndOneOfEveryKindOfCharacter(int length)
    {
        var password = SqlPasswordGenerator.GeneratePassword("sa", length);

        password.Should().HaveLength(length);
        password.Should().Match(p => p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit) && p.Any(c => "!@#$".Contains(c, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(129)]
    public void GeneratePassword_OutsideTheAllowedLengths_Throws(int length)
    {
        var act = () => SqlPasswordGenerator.GeneratePassword("sa", length);

        act.Should().Throw<ArgumentException>().WithMessage("*between 8 and 128*");
    }

    [Fact]
    public void GeneratePassword_NeverContainsTheUsername()
    {
        // a one letter username is in nearly every 8 character password, so this only passes by regenerating
        for (var i = 0; i < 50; i++)
        {
            SqlPasswordGenerator.GeneratePassword("a", 8).Should().NotContainEquivalentOf("a");
        }
    }
}

public class SqlEngineRegistryTests
{
    [Fact]
    public void HasEngine_IsTrueOnlyForTheDialectsRegistered()
    {
        var registry = new SqlEngineRegistry([StubEngine(Dialect.Postgres)]);

        registry.HasEngine(Dialect.Postgres).Should().BeTrue();
        registry.HasEngine(Dialect.MsSql).Should().BeFalse();
    }

    [Fact]
    public void GetEngine_ReturnsTheEngineForTheDialect()
    {
        var postgres = StubEngine(Dialect.Postgres);
        var registry = new SqlEngineRegistry([postgres, StubEngine(Dialect.MsSql)]);

        registry.GetEngine(Dialect.Postgres).Should().BeSameAs(postgres);
    }

    [Fact]
    public void GetEngine_ForADialectNothingProvides_SaysWhichPluginToCompose()
    {
        var registry = new SqlEngineRegistry([]);

        var act = () => registry.GetEngine(Dialect.MsSql);

        act.Should().Throw<InvalidOperationException>().WithMessage("*'MsSql'*ISqlServer*");
    }

    private static IDatabaseEngine StubEngine(Dialect dialect)
    {
        var engine = Substitute.For<IDatabaseEngine>();
        engine.Dialect.Returns(dialect);
        return engine;
    }
}

public class DialectTests
{
    [Theory]
    [InlineData(Dialect.MsSql, "sqlserver")]
    [InlineData(Dialect.Postgres, "postgresql")]
    public void ToGrateDatabaseType_IsTheValueGrateExpects(Dialect dialect, string expected)
    {
        dialect.ToGrateDatabaseType().Should().Be(expected);
    }

    [Fact]
    public void ToGrateDatabaseType_ForAnUnknownDialect_Throws()
    {
        var act = () => ((Dialect)99).ToGrateDatabaseType();

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
