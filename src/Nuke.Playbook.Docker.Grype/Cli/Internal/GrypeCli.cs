using System.Diagnostics.CodeAnalysis;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.Docker;
using Nuke.Playbook.Exceptions;

namespace Nuke.Playbook.Docker.Grype.Cli.Internal;

[SuppressMessage("Performance", "CA1812", Justification = "This class is instantiated via DI")]
internal sealed class GrypeCli : IGrypeCli, IDisposable
{
    // The official image, pinned to a version and its digest: what runs is what was looked at. Grype is not told to update itself, so a newer one only arrives when
    // this is changed by hand.
    internal const string GrypeImage = "anchore/grype:v0.122.1@sha256:661583704a253c0448ed63998b5ea2cd9d5a76ee71eedc4aed439b8ce3e93a1c";

    // Grype's database of vulnerabilities is a large download, so it is kept in a docker volume for the images of the build to share (not a folder of this
    // repository, which the container would fill with files only root can delete). The volume is the build's own, and is removed when the build ends: builds that
    // run at the same time, on one docker host, would otherwise replace the database under each other. The cost is a download for each build.
    private readonly string _databaseVolume = $"nuke-playbook-grype-db-{Guid.NewGuid():N}";
    private bool _databaseVolumeUsed;

    internal string DatabaseVolume => this._databaseVolume;

    public string Scan(AbsolutePath archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        // the scanner sees only the folder holding the archive, read only: a saved image, so no docker daemon is needed (or reachable)
        var input = $"{archive.Parent}:/in:ro";
        var database = $"{this._databaseVolume}:/db";
        this._databaseVolumeUsed = true;
        try
        {
            var output = DockerTasks.Docker(
                $"run --rm --volume {input} --volume {database} --env GRYPE_DB_CACHE_DIR=/db {GrypeImage:r} docker-archive:/in/{archive.Name:r} --output json --quiet",
                logOutput: false,
                logInvocation: true);

            return string.Join('\n', output.Where(o => o.Type == OutputType.Std).Select(o => o.Text));
        }
        catch (ProcessException exception)
        {
            throw new BuildConfigurationException($"Grype could not scan {archive.Name}. {exception.Message}", exception);
        }
    }

    // the build ends with the container being disposed, which removes the volume whether it passed or failed
    public void Dispose()
    {
        if (!this._databaseVolumeUsed)
        {
            return;
        }

        this._databaseVolumeUsed = false;
        DockerTasks.Docker($"volume rm --force {this._databaseVolume}", logOutput: false, logInvocation: false, exitHandler: _ => null);
    }
}
