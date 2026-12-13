#nullable enable
using System.Globalization;
using System.Text.Json;
using Cdp.ScriptableIde;
using HotChocolate;

namespace CdpMcp.GraphQl;

/// <summary>Tier D knowledge nested Query — write/delete stay memory mutate MCP.</summary>
internal sealed class KnowledgeReadQuery
{
    readonly CdpGraphQlCall _call;

    public KnowledgeReadQuery(CdpGraphQlCall call) => _call = call;

    public async Task<KnowledgeRecallResult> Recall(
        string query,
        string? layer = null,
        int first = 15,
        CancellationToken ct = default) =>
        await new CdpQueryRoot().Knowledge(_call, query, layer, first, ct).ConfigureAwait(false);

    public Task<EngineEnvelopeNode> Tags(string? query = null, string mode = "inventory", CancellationToken ct = default)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["mode"] = JsonSerializer.SerializeToElement(mode),
        };
        if (!string.IsNullOrWhiteSpace(query))
            args["query"] = JsonSerializer.SerializeToElement(query);
        return DispatchAsync("memory_world_knowledge_tags", "knowledge_tags/v0", args, ct);
    }

    public Task<EngineEnvelopeNode> Read(string path, string mode = "full", CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["path"] = JsonSerializer.SerializeToElement(path),
            ["mode"] = JsonSerializer.SerializeToElement(mode),
        };
        return DispatchAsync("memory_world_kb_get", "knowledge_read/v0", args, ct);
    }

    public Task<EngineEnvelopeNode> List(string? subdir = null, CancellationToken ct = default)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(subdir))
            args["subdir"] = JsonSerializer.SerializeToElement(subdir);
        return DispatchAsync("memory_world_kb_list", "knowledge_list/v0", args, ct);
    }

    /// <summary>Typed OKF bundle graph query with recursive boolean where-filter (AND/OR/NOT over any YAML field and edges).</summary>
    public async Task<KnowledgeConceptConnection> Concepts(
        KnowledgeConceptFilterInput? where = null,
        string? query = null,
        string? subdir = null,
        string facet = "world",
        bool includeFields = false,
        int first = 50,
        CancellationToken ct = default)
    {
        var normFacet = string.IsNullOrWhiteSpace(facet) ? "world" : facet.Trim().ToLowerInvariant();
        var toolName = normFacet switch
        {
            "world" => "memory_world_kb_list",
            "project" => "memory_project_kb_list",
            "skill" => "memory_skill_kb_list",
            _ => throw new GraphQLException($"unsupported_facet: '{facet}'. Expected world | project | skill.")
        };

        if (_call.DispatchToolAsync is null)
            throw new GraphQLException($"dispatch_unavailable: need DispatchToolAsync for {toolName}");

        var clampedFirst = Math.Clamp(first, 1, 500);
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["limit"] = JsonSerializer.SerializeToElement(clampedFirst),
            ["include_fields"] = JsonSerializer.SerializeToElement(includeFields),
        };

        if (!string.IsNullOrWhiteSpace(subdir))
            args["subdir"] = JsonSerializer.SerializeToElement(subdir.Trim());
        if (!string.IsNullOrWhiteSpace(query))
            args["query"] = JsonSerializer.SerializeToElement(query.Trim());

        var whereEl = where?.ToWhereJsonElement();
        if (whereEl.HasValue)
        {
            args["where"] = whereEl.Value;
        }
        else if (string.IsNullOrWhiteSpace(query))
        {
            args["where"] = JsonSerializer.SerializeToElement(new { id = new { exists = true } });
        }

        string json;
        try
        {
            json = await _call.DispatchToolAsync(toolName, args, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            throw new GraphQLException($"invalid_filter: {ex.Message}");
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.False)
        {
            var err = root.TryGetProperty("error", out var errEl) ? errEl.GetString() : "concepts_failed";
            throw new GraphQLException($"{err}: {toolName} failed");
        }

        var total = root.TryGetProperty("total", out var totEl) && totEl.TryGetInt32(out var tot) ? tot : 0;
        var returned = root.TryGetProperty("returned", out var retEl) && retEl.TryGetInt32(out var ret) ? ret : 0;
        var cache = root.TryGetProperty("cache", out var cacheEl) && cacheEl.ValueKind == JsonValueKind.String
            ? cacheEl.GetString()
            : null;

        var nodes = new List<KnowledgeConceptNode>();
        if (root.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in filesEl.EnumerateArray())
            {
                var path = OptStr(item, "path") ?? "";
                var id = OptStr(item, "id") ?? path;
                var type = OptStr(item, "type") ?? "Concept";
                var title = OptStr(item, "title") ?? id;
                var description = OptStr(item, "description");
                var status = OptStr(item, "status") ?? "stable";
                var trust = OptStr(item, "trust") ?? "Unverified";
                var contour = OptStr(item, "contour");
                var domain = OptStr(item, "domain");
                var world = OptStr(item, "world");
                var layer = OptStr(item, "layer");
                var scope = OptStr(item, "scope");
                var project = OptStr(item, "project");
                var epistemic = OptStr(item, "epistemic");
                var outDeg = item.TryGetProperty("out_degree", out var od) && od.TryGetInt32(out var odVal) ? odVal : 0;
                var inDeg = item.TryGetProperty("in_degree", out var idg) && idg.TryGetInt32(out var idVal) ? idVal : 0;

                var fields = new List<KnowledgeFieldEntry>();
                if (item.TryGetProperty("fields", out var fieldsEl) && fieldsEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in fieldsEl.EnumerateObject())
                    {
                        fields.Add(new KnowledgeFieldEntry(prop.Name, FormatFieldValue(prop.Value)));
                    }
                }

                var anchor = !string.IsNullOrWhiteSpace(path)
                    ? Anchor.File(path)
                    : Anchor.File(id + ".md");

                nodes.Add(new KnowledgeConceptNode(
                    id,
                    path,
                    type,
                    title,
                    description,
                    status,
                    trust,
                    contour,
                    domain,
                    world,
                    layer,
                    scope,
                    project,
                    epistemic,
                    outDeg,
                    inDeg,
                    fields,
                    anchor));
            }
        }

        if (returned == 0 && nodes.Count > 0)
            returned = nodes.Count;

        return new KnowledgeConceptConnection(total, returned, cache, normFacet, nodes);
    }

    static string? OptStr(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    static string? FormatFieldValue(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => el.GetString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => el.TryGetInt64(out var l)
            ? l.ToString(CultureInfo.InvariantCulture)
            : el.GetDouble().ToString(CultureInfo.InvariantCulture),
        _ => el.GetRawText()
    };

    public Task<EngineEnvelopeNode> Definition(
        string definitionId,
        string? packId = null,
        string? packPath = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionId);
        var args = PackArgs(packId, packPath);
        args["definition_id"] = JsonSerializer.SerializeToElement(definitionId);
        return DispatchAsync("memory_world_get_definition", "knowledge_definition/v0", args, ct);
    }

    public Task<EngineEnvelopeNode> Procedure(
        string? procedureId = null,
        string? packId = null,
        string? packPath = null,
        CancellationToken ct = default)
    {
        var args = PackArgs(packId, packPath);
        if (!string.IsNullOrWhiteSpace(procedureId))
            args["procedure_id"] = JsonSerializer.SerializeToElement(procedureId);
        return DispatchAsync("memory_world_get_procedure", "knowledge_procedure/v0", args, ct);
    }

    public Task<EngineEnvelopeNode> Process(
        string? processId = null,
        string? packId = null,
        string? packPath = null,
        CancellationToken ct = default)
    {
        var args = PackArgs(packId, packPath);
        if (!string.IsNullOrWhiteSpace(processId))
            args["process_id"] = JsonSerializer.SerializeToElement(processId);
        return DispatchAsync("memory_world_get_process", "knowledge_process/v0", args, ct);
    }

    public Task<EngineEnvelopeNode> Packs(
        string? packId = null,
        string? packPath = null,
        CancellationToken ct = default) =>
        DispatchAsync("memory_world_list_pack", "knowledge_packs/v0", PackArgs(packId, packPath), ct);

    public Task<EngineEnvelopeNode> RadiusGate(
        double deltaRadius,
        int? openHypothesisCount = null,
        string? claim = null,
        CancellationToken ct = default)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["delta_radius"] = JsonSerializer.SerializeToElement(deltaRadius),
        };
        if (openHypothesisCount is { } ohc)
            args["open_hypothesis_count"] = JsonSerializer.SerializeToElement(ohc);
        if (!string.IsNullOrWhiteSpace(claim))
            args["claim"] = JsonSerializer.SerializeToElement(claim);
        return DispatchAsync("memory_world_radius_gate_check", "knowledge_radius_gate/v0", args, ct);
    }

    /// <summary>L0/L1 hot slice — parity with <c>memory_session_read_hot_context</c> (ADR-0233).</summary>
    public Task<EngineEnvelopeNode> HotContext(
        string? activeScope = null,
        string? workspacePath = null,
        CancellationToken ct = default)
    {
        var args = SessionHotArgs(workspacePath);
        if (!string.IsNullOrWhiteSpace(activeScope))
            args["active_scope"] = JsonSerializer.SerializeToElement(activeScope.Trim());
        return DispatchAsync("memory_session_read_hot_context", "knowledge_hot_context/v0", args, ct);
    }

    /// <summary>Router-first context pack — parity with <c>memory_session_route_context</c>.</summary>
    public Task<EngineEnvelopeNode> RouteContext(
        string query,
        string? activeScope = null,
        int? maxSections = null,
        int? maxChars = null,
        string? workspacePath = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var args = SessionHotArgs(workspacePath);
        args["query"] = JsonSerializer.SerializeToElement(query.Trim());
        if (!string.IsNullOrWhiteSpace(activeScope))
            args["active_scope"] = JsonSerializer.SerializeToElement(activeScope.Trim());
        if (maxSections is { } ms)
            args["max_sections"] = JsonSerializer.SerializeToElement(Math.Clamp(ms, 1, 20));
        if (maxChars is { } mc)
            args["max_chars"] = JsonSerializer.SerializeToElement(Math.Clamp(mc, 1000, 40_000));
        return DispatchAsync("memory_session_route_context", "knowledge_route_context/v0", args, ct);
    }

    Dictionary<string, JsonElement> SessionHotArgs(string? workspacePath)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var ws = !string.IsNullOrWhiteSpace(workspacePath)
            ? workspacePath.Trim()
            : FirstNonEmpty(_call.Session.ProjectRoot, _call.Session.ScmRoot);
        if (!string.IsNullOrWhiteSpace(ws))
            args["workspace_path"] = JsonSerializer.SerializeToElement(ws);
        return args;
    }

    static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
                return v;
        }

        return null;
    }

    static Dictionary<string, JsonElement> PackArgs(string? packId, string? packPath)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(packId))
            args["pack_id"] = JsonSerializer.SerializeToElement(packId);
        if (!string.IsNullOrWhiteSpace(packPath))
            args["pack_path"] = JsonSerializer.SerializeToElement(packPath);
        return args;
    }

    async Task<EngineEnvelopeNode> DispatchAsync(
        string tool,
        string schema,
        Dictionary<string, JsonElement> args,
        CancellationToken ct)
    {
        if (_call.DispatchToolAsync is null)
            throw new GraphQLException($"dispatch_unavailable: need DispatchToolAsync for {tool}");

        var json = await _call.DispatchToolAsync(tool, args, ct).ConfigureAwait(false);
        json = EnsureJsonEnvelope(json, schema);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var ok = !(root.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.False);
        var hint = root.TryGetProperty("hint", out var h) ? h.GetString()
            : root.TryGetProperty("error", out var e) ? e.GetString() : null;
        return new EngineEnvelopeNode(schema, ok, json, hint);
    }

    static string EnsureJsonEnvelope(string raw, string schema)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return """{"ok":false,"error":"empty"}""";
        ReadOnlySpan<char> t = raw.AsSpan().TrimStart();
        if (t.Length > 0 && t[0] == '{')
            return raw;
        return JsonSerializer.Serialize(new { ok = true, schema, content = raw });
    }
}
