using Nuke.Common.IO;

namespace Nuke.Playbook.Docker.Internal;

/// <summary>
/// The images of this build as archive files (<c>docker save</c>), saved once however many things read them: the bill of materials of an image and the scanners
/// of it each read the same file, and none of them is given the docker daemon. The files are removed when the build ends.
/// </summary>
internal interface IImageArchives
{
    /// <summary>The archive of the image, saved the first time it is asked for. An image that is not in the local docker is pulled first when <paramref name="pullFirst"/> says so.</summary>
    AbsolutePath Get(string image, bool pullFirst);

    /// <summary>Removes the archive of the image, when what needs it is done with it: they are large, and a build of many images would otherwise hold all of them at once.</summary>
    void Release(string image);
}
