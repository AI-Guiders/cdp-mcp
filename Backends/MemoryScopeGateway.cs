using System.Text.Json;
using Cdp.Core;

namespace CdpMcp.Backends;

/// <summary>
/// Injects default knowledge roots and rejects paths outside the facet's allowed roots.
/// </summary>
internal sealed class MemoryScopeGateway
{
    private static readonly HashSet<string> KnowledgeTools = new(StringComparer.Ordinal)
    {
        "knowledge_tags",
        "recall_knowledge",
        "kb_get",
        "kb_list",
        "kb_add",
        "kb_update",
        "kb_delete",
        "validate_sections",
        "normalize_sections"
    };

    private static readonly HashSet<string> PackTools = new(StringComparer.Ordinal)
    {
        "get_definition",
        "list_pack",
        "get_process",
        "get_procedure",
        "radius_gate_check"
    };

    private readonly string _domain;
    private readonly IReadOnlyList<string> _roots;
    private readonly bool _allowPlaybooksUnderWorlds;

    public MemoryScopeGateway(string domain, IReadOnlyList<string> roots, bool allowPlaybooksUnderWorlds = false)
    {
        _domain = domain;
        _roots = roots.Select(NormalizeRoot).Where(r => r.Length > 0).ToArray();
        if (_roots.Count == 0)
            throw new InvalidOperationException($"Facet '{domain}' has no roots configured.");
        _allowPlaybooksUnderWorlds = allowPlaybooksUnderWorlds;
    }

    public IReadOnlyList<string> Roots => _roots;

    public IReadOnlyDictionary<string, JsonElement> Apply(
        string underlyingName,
        IReadOnlyDictionary<string, JsonElement> args)
    {
        if (PackTools.Contains(underlyingName))
            return ApplyPackTool(underlyingName, args);

        if (!KnowledgeTools.Contains(underlyingName))
            return args;

        var dict = args.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

        // GraphQL knowledge.read and Citizen wire may pass file_path=; kb_* expects path=.
        if (underlyingName is "kb_get" or "kb_add" or "kb_update" or "kb_delete")
        {
            if (HasNonEmpty(dict, "file_path") && !HasNonEmpty(dict, "path"))
                dict["path"] = dict["file_path"];
            dict.Remove("file_path");

            if (underlyingName is "kb_add" && HasNonEmpty(dict, "dir"))
                ApplyPathArg(dict, "dir", injectIfEmpty: false);

            if (underlyingName is "kb_update" && HasNonEmpty(dict, "move_to"))
                ApplyPathArg(dict, "move_to", injectIfEmpty: false);
        }

        // validate_sections / normalize_sections still take file_path=.
        if (underlyingName is "validate_sections" or "normalize_sections")
        {
            if (HasNonEmpty(dict, "path") && !HasNonEmpty(dict, "file_path"))
                dict["file_path"] = dict["path"];
        }

        // file_path: validate when set (validate/normalize); never invent a file.
        if (HasNonEmpty(dict, "file_path") || (dict.TryGetValue("file_path", out var fpEl)
            && fpEl.ValueKind == JsonValueKind.String))
        {
            ApplyPathArg(dict, "file_path", injectIfEmpty: false);
        }

        // subdir/path: list injects facet root; knowledge_tags federated recall does not (CDP-ADR-0210).
        var listLike = underlyingName is "kb_list";
        // Citizen wire uses path=; AN list/tags only read subdir — mirror before inject.
        if (listLike && HasNonEmpty(dict, "path") && !HasNonEmpty(dict, "subdir"))
            dict["subdir"] = dict["path"];

        if (underlyingName is "knowledge_tags" or "recall_knowledge")
        {
            if (HasNonEmpty(dict, "path") && !HasNonEmpty(dict, "subdir"))
                dict["subdir"] = dict["path"];
            if (IsHubListMarker(dict, "subdir") || IsHubListMarker(dict, "path"))
            {
                dict.Remove("subdir");
                dict.Remove("path");
            }
            if (HasNonEmpty(dict, "subdir"))
                ApplyPathArg(dict, "subdir", injectIfEmpty: false);
        }
        else if (listLike || HasNonEmpty(dict, "subdir"))
        {
            // path=. / subdir=. = hub-only for kb_list — never PreferInject worlds over it.
            var hubList = listLike
                && (IsHubListMarker(dict, "subdir") || IsHubListMarker(dict, "path"));
            ApplyPathArg(dict, "subdir", injectIfEmpty: listLike && !hubList);
        }

        if (HasNonEmpty(dict, "path") || (dict.TryGetValue("path", out var pathEl)
            && pathEl.ValueKind == JsonValueKind.String && underlyingName is "kb_get" or "kb_add" or "kb_update" or "kb_delete"))
            ApplyPathArg(dict, "path", injectIfEmpty: false);

        return dict;
    }

    private IReadOnlyDictionary<string, JsonElement> ApplyPackTool(
        string underlyingName,
        IReadOnlyDictionary<string, JsonElement> args)
    {
        var dict = args.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        dict["allowed_roots"] = JsonSerializer.SerializeToElement(_roots.ToArray());

        if (HasNonEmpty(dict, "pack_path"))
            ApplyPathArg(dict, "pack_path", injectIfEmpty: false);

        // Dogfood defaults: skill → consumer; world callers pass pack_id (epistemic-scene).
        if (_domain == CdpDomains.MemorySkill
            && underlyingName is "get_definition" or "get_process" or "get_procedure" or "list_pack"
            && !HasNonEmpty(dict, "pack_id")
            && !HasNonEmpty(dict, "pack_path"))
        {
            SetString(dict, "pack_id", "agent-operations-cdp");
        }

        if (_domain == CdpDomains.MemoryWorld
            && underlyingName is "get_definition" or "get_process" or "get_procedure" or "list_pack"
            && !HasNonEmpty(dict, "pack_id")
            && !HasNonEmpty(dict, "pack_path"))
        {
            SetString(dict, "pack_id", "epistemic-scene");
        }

        return dict;
    }

    private void ApplyPathArg(Dictionary<string, JsonElement> dict, string key, bool injectIfEmpty)
    {
        var present = dict.TryGetValue(key, out var el);
        var raw = present && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            if (!injectIfEmpty)
                return;
            // Prefer real subdir roots; "." is hub-only and not a list inject default.
            var inject = _roots.FirstOrDefault(static r => r is not ".") ?? _roots[0];
            if (inject is ".")
                return;
            SetString(dict, key, inject);
            return;
        }

        var normalized = NormalizeRelative(raw);
        EnsureAllowed(normalized);
        SetString(dict, key, normalized);
    }

    private void EnsureAllowed(string relative)
    {
        if (IsUnderAnyRoot(relative))
            return;

        if (_allowPlaybooksUnderWorlds && IsPlaybookUnderWorlds(relative))
            return;

        var roots = string.Join(", ", _roots);
        var tip = !relative.Contains('/')
            ? $"knowledge-root hub files need {_domain} root '.' (e.g. SHOWCASE.md, index-*.md) — not project/skill subdirs."
            : $"use another memory_* facet (e.g. {CdpDomains.MemoryWorld}, {CdpDomains.MemoryProject}, {CdpDomains.MemorySkill}).";
        throw new ArgumentException(
            $"Path '{relative}' is outside {_domain} roots [{roots}]; {tip}");
    }

private static bool IsHubListMarker(Dictionary<string, JsonElement> dict, string key)
    {
        if (!HasNonEmpty(dict, key))
            return false;
        var raw = dict[key].GetString();
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        try
        {
            return NormalizeRelative(raw) is ".";
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

        private bool IsUnderAnyRoot(string relative)
    {
        foreach (var root in _roots)
        {
            // "." = knowledge-root hub only (SHOWCASE.md, index-*.md) — no subdirectory.
            if (root is ".")
            {
                if (relative.Length > 0 && !relative.Contains('/'))
                    return true;
                continue;
            }

            if (relative.Equals(root, StringComparison.OrdinalIgnoreCase)
                || relative.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsPlaybookUnderWorlds(string relative)
    {
        if (!relative.StartsWith("worlds/", StringComparison.OrdinalIgnoreCase))
            return false;
        var name = Path.GetFileName(relative.Replace('\\', '/'));
        return name.StartsWith("playbook-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("playbook", StringComparison.OrdinalIgnoreCase);
    }

    internal static string NormalizeRelative(string path)
    {
        var p = path.Replace('\\', '/').Trim();
        while (p.StartsWith("./", StringComparison.Ordinal))
            p = p[2..];
        p = p.Trim('/');
        if (p.Length == 0)
            return p;
        if (p.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(path)
            || p.StartsWith('/'))
        {
            throw new ArgumentException(
                $"Path '{path}' is invalid (no absolute paths or '..' segments). Use a relative knowledge/ path.");
        }

        while (p.Contains("//", StringComparison.Ordinal))
            p = p.Replace("//", "/", StringComparison.Ordinal);
        return p;
    }

    private static string NormalizeRoot(string root) =>
        string.IsNullOrWhiteSpace(root) ? "" : NormalizeRelative(root);

    private static bool HasNonEmpty(Dictionary<string, JsonElement> dict, string key) =>
        dict.TryGetValue(key, out var el)
        && el.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(el.GetString());

    private static void SetString(Dictionary<string, JsonElement> dict, string key, string value) =>
        dict[key] = JsonSerializer.SerializeToElement(value);
}
