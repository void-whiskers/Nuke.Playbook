using Nuke.Playbook.Component;
using Nuke.Playbook.Docker;
using Nuke.Playbook.Docker.Actions;
using Nuke.Playbook.Docker.Meta;
using Nuke.Playbook.Meta;
using Nuke.Playbook.Sql.Action;
using Nuke.Playbook.Sql.Engine;

namespace Nuke.Playbook.Sql;

public class SqlComponent : IBuildComponent
{
    /// <summary>The tag a database image gets when a release is promoted: the schema about to be released.</summary>
    public const string CurrentSchemaTag = "current-schema";

    private readonly ISqlEngineRegistry _engineRegistry;
    private readonly IDockerImageResolver _images;

    public SqlComponent(IDockerImageResolver images, ISqlEngineRegistry engineRegistry)
    {
        this._images = images;
        this._engineRegistry = engineRegistry;
    }

    public virtual void CreateActions(MetaFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // find any sql packages
        var sql = ReadSql(context);
        if (sql == null || !context.File.HasTable("package") || !this.TryGetDialect(sql, context, out var dialect))
        {
            return;
        }

        // a database is built, migrated and verified as a docker image
        var docker = this._images.Read(context);
        if (docker == null)
        {
            context.AddError("[sql] needs a [docker] table: a database is built, migrated and verified as a docker image");
            return;
        }

        var dockerFile = this._images.SingleDockerFile(context, docker, "sql project");
        if (dockerFile == null)
        {
            return;
        }

        context.AddAction(this._images.CreateApplicationImage(
            WithCurrentSchemaTag(docker),
            dockerFile,
            configuring: (action, builder, version) =>
                DockerImage.DefaultConfiguration(action, builder, version)
                    .WithBuildArg($"package_version={version.VersionAtBuildTime}")
                    .WithBuildArg($"package_name={action.NativeName}")
                    .WithBuildArg($"database_type={dialect.ToGrateDatabaseType()}")));

        // if we have a docker image we also have a schema to verify
        context.AddAction(new GrateDatabaseVerification
        {
            Dialect = dialect,
            Schemas = sql.Schemas,
            IgnoredObjects = sql.Ignored,
            VerificationTagName = sql.VerificationDockerTag,
            LocalBase = docker.Info.LocalBase,
        });
    }

    private static SqlMeta? ReadSql(MetaFileContext context) =>
        context.File.Data.Get("sql", n => new SqlMeta
        {
            Dialect = n.GetEnum<Dialect>("dialect"),
            VerificationDockerTag = n.GetString("verificationDockerTag") ?? "latest",
            Schemas = n.GetStringList("schemas") ?? [],
            Ignored = n.GetStringList("ignored") ?? [],
        });

    private bool TryGetDialect(SqlMeta sql, MetaFileContext context, out Dialect dialect)
    {
        dialect = sql.Dialect.GetValueOrDefault();
        return context.Require(
                   sql.Dialect.HasValue,
                   "[sql] dialect is required, e.g. dialect = 'sqlserver' - it must be one of: " + string.Join(", ", Enum.GetNames<Dialect>()))
               && context.Require(
                   this._engineRegistry.HasEngine(dialect),
                   $"[sql] dialect '{sql.Dialect}' does not have an engine registered, ensure you have included it on your build definition");
    }

    // the image's own tags are only used when a release is promoted, so listing the tag here is all it takes to keep it off candidates
    private static DockerMeta WithCurrentSchemaTag(DockerMeta docker) =>
        docker.Info.Tags.Contains(CurrentSchemaTag, StringComparer.Ordinal)
            ? docker
            : docker with { Info = docker.Info with { Tags = [.. docker.Info.Tags, CurrentSchemaTag] } };
}
