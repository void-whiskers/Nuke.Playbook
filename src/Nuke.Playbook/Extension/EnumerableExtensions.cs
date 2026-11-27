using Version = Nuke.Playbook.Versioning.Version;

namespace Nuke.Playbook.Extension;

public static class EnumerableExtensions
{
    public static Version? GetLatestVersionFromTags(this IEnumerable<string> tags) =>
        tags.Select(t => Version.TryParse(t, out var item) ? item : null)
            .Where(x => x != null)
            .Cast<Version>()
            .OrderByDescending(v => v)
            .FirstOrDefault();

    public static IEnumerable<TResult> LeftJoin<TLeft, TRight, TKey, TResult>
    (
        this IEnumerable<TLeft> left, IEnumerable<TRight> right, Func<TLeft, TKey> leftKey, Func<TRight, TKey> rightKey,
        Func<TLeft, TRight?, TResult> result
    )
    {
        // because writing this every time is messy and boring.
        return left.GroupJoin(right, leftKey, rightKey, (l, r) => new { l, r })
            .SelectMany(
                o => o.r.DefaultIfEmpty(),
                (l, r) => new { lft = l.l, rght = r })
            .Select(o => result.Invoke(o.lft, o.rght));
    }
}
