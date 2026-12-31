using System.IO;

namespace ArmouryX.Data;

public static class DesignGroupPath
{
    public static IEnumerable<string> GetAncestors(string fullPath)
    {
        var segments = fullPath.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '/', '\\'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var ancestors = new List<string>(Math.Max(0, segments.Length - 1));

        for (var length = 1; length < segments.Length; length++)
            ancestors.Add(string.Join('\\', segments.Take(length)));

        return ancestors;
    }
}
