using Cdp.Deploy.Generated;

namespace Cdp.Deploy;

/// <summary>Longest-prefix deploy command head resolve without GDL catalog runtime.</summary>
static class DeployCatalogPathResolver
{
    public readonly record struct Resolution(
        string CanonicalPath,
        string ArgTail,
        bool IsCatalogMatch,
        bool IsExactPathMatch,
        bool EndsWithSpaceAfterPath,
        bool HasArgTailContent);

    public static bool TryResolveBody(
        string body,
        IReadOnlyDictionary<string, CdpDeployCatalog.DeployHeadMeta> heads,
        out Resolution resolution)
    {
        resolution = default;
        ParseBody(body, out var tokens, out var endsWithSpace);
        if (tokens.Count == 0)
            return false;

        var head = tokens[0];
        if (!heads.ContainsKey(head))
            return false;

        var canonicalPath = heads.Keys.First(k => string.Equals(k, head, StringComparison.OrdinalIgnoreCase));
        var argTail = tokens.Count > 1 ? string.Join(' ', tokens.Skip(1)) : "";
        var isExact = tokens.Count == 1;
        var endsSpaceAfter = tokens.Count > 1 || endsWithSpace;

        resolution = new Resolution(
            canonicalPath,
            argTail,
            true,
            isExact,
            endsSpaceAfter,
            !string.IsNullOrWhiteSpace(argTail));
        return true;
    }

    static void ParseBody(string body, out List<string> tokens, out bool endsWithSpace)
    {
        endsWithSpace = body.EndsWith(' ');
        tokens = body.TrimEnd().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
