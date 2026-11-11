using System.Diagnostics.CodeAnalysis;
using System.IO.Abstractions;
using Nuke.Common.IO;

namespace Nuke.Playbook.File;

/// <summary>
/// The handful of AbsolutePath-shaped I/O operations System.IO.Abstractions's IFileSystem has no
/// direct equivalent for (glob, "clean then create" directory reset) - everything else goes through
/// IFileSystem.File/Directory directly.
/// </summary>
[SuppressMessage("Design", "CA1034", Justification = "The nested type is the compiler-generated container for the extension block")]
public static class FileSystemExtensions
{
    extension(IFileSystem fileSystem)
    {
        /// <summary>
        /// Nuke's AbsolutePath.GlobFiles(pattern) replacement. Every glob pattern actually used in this
        /// codebase is either a plain wildcard filename match in one directory ("*.nupkg") or that same
        /// match recursively under a "**/" prefix ("**/build.toml") - no brace expansion, alternation,
        /// or mid-path wildcards - so a full glob engine (Microsoft.Extensions.FileSystemGlobbing) would
        /// be pure overhead here. IFileSystem.Directory.EnumerateFiles already supports DOS-style *
        /// wildcards natively; this only adds the "**/" recursion prefix on top of that.
        /// </summary>
        public IReadOnlyCollection<AbsolutePath> GlobFiles(AbsolutePath directory, string pattern)
        {
            ArgumentNullException.ThrowIfNull(pattern);
            if (!fileSystem.Directory.Exists(directory))
            {
                return [];
            }

            var recursive = pattern.StartsWith("**/", StringComparison.Ordinal);
            var searchPattern = recursive ? pattern["**/".Length..] : pattern;
            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            return fileSystem.Directory
                .EnumerateFiles(directory, searchPattern, searchOption)
                .Select(f => (AbsolutePath)f)
                .ToArray();
        }

        /// <summary>AbsolutePath.CreateOrCleanDirectory() replacement - IFileSystem has no single call for this.</summary>
        public void CreateOrCleanDirectory(AbsolutePath directory)
        {
            if (fileSystem.Directory.Exists(directory))
            {
                fileSystem.Directory.Delete(directory, recursive: true);
            }

            fileSystem.Directory.CreateDirectory(directory);
        }

        /// <summary>
        /// Writes the file, creating any missing parent directories first. Replaces Nuke's AbsolutePath.WriteAllText(),
        /// which did that; IFile.WriteAllText throws DirectoryNotFoundException instead.
        /// </summary>
        public void SafeWriteAllText(AbsolutePath path, string content)
        {
            ArgumentNullException.ThrowIfNull(path);
            fileSystem.CreateParentDirectory(path);
            fileSystem.File.WriteAllText(path, content);
        }

        /// <summary>Async <see cref="SafeWriteAllText"/>.</summary>
        public Task SafeWriteAllTextAsync(AbsolutePath path, string content)
        {
            ArgumentNullException.ThrowIfNull(path);
            fileSystem.CreateParentDirectory(path);
            return fileSystem.File.WriteAllTextAsync(path, content);
        }

        /// <summary>Creates the folder the path sits in, if it is not there already.</summary>
        internal void CreateParentDirectory(AbsolutePath path)
        {
            if (path.Parent != null)
            {
                fileSystem.Directory.CreateDirectory(path.Parent);
            }
        }

        /// <summary>AbsolutePath.TouchFile(createDirectories) replacement - ensures the file exists, empty if not already there.</summary>
        public void TouchFile(AbsolutePath path, bool createDirectories = false)
        {
            ArgumentNullException.ThrowIfNull(path);
            if (createDirectories && path.Parent != null)
            {
                fileSystem.Directory.CreateDirectory(path.Parent);
            }

            if (!fileSystem.File.Exists(path))
            {
                fileSystem.File.WriteAllText(path, string.Empty);
            }
        }
    }
}
