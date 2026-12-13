#nullable enable
using System.Globalization;
using System.Text.Json;
using AgentNotes.Modeling;
using Cdp.ScriptableIde;
using HotChocolate;
using OpenKnowledgeFormat;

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

    public Task<EngineEnvelopeNode> Tags(
        string? query = null,
        string mode = "inventory",
        string? tag = null,
        string? subdir = null,
        int limit = 50,
        CancellationToken ct = default)
    {
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["mode"] = JsonSerializer.SerializeToElement(mode),
            ["limit"] = JsonSerializer.SerializeToElement(Math.Clamp(limit, 1, 500)),
        };
        if (!string.IsNullOrWhiteSpace(query))
            args["query"] = JsonSerializer.SerializeToElement(query);
        if (!string.IsNullOrWhiteSpace(tag))
            args["tag"] = JsonSerializer.SerializeToElement(tag);
        if (!string.IsNullOrWhiteSpace(subdir))
            args["subdir"] = JsonSerializer.SerializeToElement(subdir);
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

    static readonly string[] AllFacets = ["world", "project", "skill"];

    static string FacetKbTool(string facet, string op) => facet switch
    {
        "world" => $"memory_world_{op}",
        "project" => $"memory_project_{op}",
        "skill" => $"memory_skill_{op}",
        _ => throw new GraphQLException($"unsupported_facet: '{facet}'. Expected world | project | skill | all.")
    };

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
        if (_call.DispatchToolAsync is null)
            throw new GraphQLException("dispatch_unavailable: need DispatchToolAsync for knowledge.concepts");

        var clampedFirst = Math.Clamp(first, 1, 500);
        if (normFacet == "all")
        {
            var merged = new List<KnowledgeConcept>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var totalSum = 0;
            string? cacheNote = null;
            var matchedAnyFacet = false;
            Exception? lastMiss = null;

            foreach (var f in AllFacets)
            {
                KnowledgeConceptConnection part;
                try
                {
                    part = await ConceptsForSingleFacetAsync(f, where, query, subdir, includeFields, clampedFirst, ct)
                        .ConfigureAwait(false);
                }
                catch (GraphQLException ex) when (!string.IsNullOrWhiteSpace(subdir) && IsRecoverableFacetMiss(ex.Message))
                {
                    lastMiss = ex;
                    continue;
                }

                matchedAnyFacet = true;
                totalSum += part.TotalCount;
                cacheNote ??= part.Cache;
                foreach (var n in part.Nodes)
                {
                    if (seenIds.Add(n.Id))
                        merged.Add(n);
                }
            }

            if (!matchedAnyFacet && lastMiss is not null)
                throw lastMiss;

            var sliced = merged.Take(clampedFirst).ToList();
            return new KnowledgeConceptConnection(totalSum, sliced.Count, cacheNote, "all", sliced);
        }

        return await ConceptsForSingleFacetAsync(normFacet, where, query, subdir, includeFields, clampedFirst, ct)
            .ConfigureAwait(false);
    }

    async Task<KnowledgeConceptConnection> ConceptsForSingleFacetAsync(
        string normFacet,
        KnowledgeConceptFilterInput? where,
        string? query,
        string? subdir,
        bool includeFields,
        int clampedFirst,
        CancellationToken ct)
    {
        var toolName = FacetKbTool(normFacet, "kb_list");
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
            json = await _call.DispatchToolAsync!(toolName, args, ct).ConfigureAwait(false);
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

        var nodes = new List<KnowledgeConcept>();
        if (root.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in filesEl.EnumerateArray())
            {
                var path = OptStr(item, "path") ?? "";
                var id = OptStr(item, "id") ?? path;
                var type = OptStr(item, "type") ?? "Concept";
                var title = OptStr(item, "title") ?? id;
                var description = OptStr(item, "description");
                var status = ParseStatus(OptStr(item, "status"));
                var trust = ParseTrust(OptStr(item, "trust"));
                var tags = ExtractStringArray(item, "tags");
                var outDeg = item.TryGetProperty("out_degree", out var od) && od.TryGetInt32(out var odVal) ? odVal : 0;
                var inDeg = item.TryGetProperty("in_degree", out var idg) && idg.TryGetInt32(out var idVal) ? idVal : 0;

                var fields = ExtractFieldEntries(item, "fields");
                var facetEdges = BuildFacetEdgesFromListItem(item, type, status, trust, fields);

                var anchor = !string.IsNullOrWhiteSpace(path)
                    ? Anchor.File(path)
                    : Anchor.File(id + ".md");

                var capturedPath = string.IsNullOrWhiteSpace(path) ? null : path;
                var capturedId = string.IsNullOrWhiteSpace(id) ? null : id;

                nodes.Add(new KnowledgeConcept(
                    id,
                    path,
                    normFacet,
                    type,
                    title,
                    description,
                    status,
                    trust,
                    tags,
                    outDeg,
                    inDeg,
                    fields,
                    facetEdges,
                    anchor,
                    detailLoader: token => LoadDetailSnapshotAsync(normFacet, capturedPath, capturedId, 5, token)));
            }
        }

        if (returned == 0 && nodes.Count > 0)
            returned = nodes.Count;

        return new KnowledgeConceptConnection(total, returned, cache, normFacet, nodes);
    }

    /// <summary>Typed single OKF concept vertex in G = (V, E, L) with frontmatter fields, labeled edges, and sections (reuses memory_*_kb_get).</summary>
    public async Task<KnowledgeConcept> Concept(
        string? path = null,
        string? id = null,
        string facet = "world",
        int previewLines = 5,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) && string.IsNullOrWhiteSpace(id))
            throw new GraphQLException("path_or_id_required: specify path or id for knowledge.concept.");

        if (_call.DispatchToolAsync is null)
            throw new GraphQLException("dispatch_unavailable: need DispatchToolAsync for knowledge.concept");

        var normFacet = string.IsNullOrWhiteSpace(facet) ? "world" : facet.Trim().ToLowerInvariant();
        var clampedPreview = Math.Clamp(previewLines, 1, 40);

        if (normFacet == "all")
        {
            Exception? lastMiss = null;
            foreach (var f in AllFacets)
            {
                try
                {
                    return await ConceptForSingleFacetAsync(f, path, id, clampedPreview, ct).ConfigureAwait(false);
                }
                catch (GraphQLException ex) when (IsRecoverableFacetMiss(ex.Message))
                {
                    lastMiss = ex;
                }
                catch (ArgumentException ex) when (IsRecoverableFacetMiss(ex.Message))
                {
                    lastMiss = ex;
                }
                catch (FileNotFoundException ex)
                {
                    lastMiss = ex;
                }
            }

            throw new GraphQLException($"concept_not_found: '{path ?? id}' not found in world, project, or skill ({lastMiss?.Message}).");
        }

        return await ConceptForSingleFacetAsync(normFacet, path, id, clampedPreview, ct).ConfigureAwait(false);
    }

    async Task<KnowledgeConceptDetailSnapshot> LoadDetailSnapshotAsync(
        string normFacet,
        string? path,
        string? id,
        int previewLines,
        CancellationToken ct)
    {
        using var doc = await FetchOutlineJsonAsync(normFacet, path, id, previewLines, ct).ConfigureAwait(false);
        return ParseDetailSnapshot(doc.RootElement);
    }

    async Task<KnowledgeConcept> ConceptForSingleFacetAsync(
        string normFacet,
        string? path,
        string? id,
        int clampedPreview,
        CancellationToken ct)
    {
        using var doc = await FetchOutlineJsonAsync(normFacet, path, id, clampedPreview, ct).ConfigureAwait(false);
        var root = doc.RootElement;

        var filePath = OptStr(root, "file_path") ?? (path?.Trim() ?? "");
        var fm = root.TryGetProperty("frontmatter", out var fmEl) && fmEl.ValueKind == JsonValueKind.Object
            ? fmEl
            : default;

        var snap = ParseDetailSnapshot(root);

        var graphEl = root.TryGetProperty("graph", out var gEl) && gEl.ValueKind == JsonValueKind.Object
            ? gEl
            : default;

        var conceptId = (graphEl.ValueKind == JsonValueKind.Object ? OptStr(graphEl, "concept_id") : null)
            ?? DeriveConceptId(filePath);
        var type = (fm.ValueKind == JsonValueKind.Object ? OptStr(fm, "type") : null) ?? "Concept";
        var title = (fm.ValueKind == JsonValueKind.Object ? OptStr(fm, "title") : null) ?? conceptId;
        var description = fm.ValueKind == JsonValueKind.Object ? OptStr(fm, "description") : null;
        var status = ParseStatus(fm.ValueKind == JsonValueKind.Object ? OptStr(fm, "status") : null);
        var trust = ParseTrust(fm.ValueKind == JsonValueKind.Object ? OptStr(fm, "trust") : null);

        var anchor = Anchor.File(string.IsNullOrWhiteSpace(filePath) ? conceptId + ".md" : filePath);

        return new KnowledgeConcept(
            conceptId,
            filePath,
            normFacet,
            type,
            title,
            description,
            status,
            trust,
            snap.Tags,
            snap.SemanticOutgoing.Count,
            snap.SemanticIncoming.Count,
            snap.Fields,
            snap.FacetEdges,
            anchor,
            snap.SemanticOutgoing,
            snap.SemanticIncoming,
            snap.SectionIds,
            snap.Sections);
    }

    async Task<JsonDocument> FetchOutlineJsonAsync(
        string normFacet,
        string? path,
        string? id,
        int clampedPreview,
        CancellationToken ct)
    {
        var toolName = FacetKbTool(normFacet, "kb_get");
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["mode"] = JsonSerializer.SerializeToElement("outline"),
            ["preview_lines"] = JsonSerializer.SerializeToElement(clampedPreview),
        };

        if (!string.IsNullOrWhiteSpace(path))
            args["path"] = JsonSerializer.SerializeToElement(path.Trim());
        if (!string.IsNullOrWhiteSpace(id))
            args["id"] = JsonSerializer.SerializeToElement(id.Trim());

        string json;
        try
        {
            json = await _call.DispatchToolAsync!(toolName, args, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            throw new GraphQLException($"invalid_concept_ref: {ex.Message}");
        }
        catch (FileNotFoundException ex)
        {
            throw new GraphQLException($"concept_not_found: {ex.Message}");
        }

        var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.False)
        {
            var err = OptStr(doc.RootElement, "error") ?? "concept_failed";
            doc.Dispose();
            throw new GraphQLException($"{err}: {toolName} failed");
        }

        return doc;
    }

    static KnowledgeConceptDetailSnapshot ParseDetailSnapshot(JsonElement root)
    {
        var fm = root.TryGetProperty("frontmatter", out var fmEl) && fmEl.ValueKind == JsonValueKind.Object
            ? fmEl
            : default;

        var fields = fm.ValueKind == JsonValueKind.Object
            ? ExtractFieldEntries(root, "frontmatter")
            : new List<KnowledgeFieldEntry>();

        var tags = fm.ValueKind == JsonValueKind.Object
            ? ExtractStringArray(fm, "tags")
            : Array.Empty<string>();

        var graphEl = root.TryGetProperty("graph", out var gEl) && gEl.ValueKind == JsonValueKind.Object
            ? gEl
            : default;

        var sectionIds = new List<string>();
        if (root.TryGetProperty("section_ids", out var sIdsEl) && sIdsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in sIdsEl.EnumerateArray())
            {
                if (s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } sid)
                    sectionIds.Add(sid);
            }
        }

        var sections = new List<KnowledgeSectionNode>();
        if (root.TryGetProperty("sections", out var secsEl) && secsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in secsEl.EnumerateArray())
            {
                var sid = OptStr(s, "id") ?? "";
                var stitle = OptStr(s, "title");
                var preview = OptStr(s, "preview");
                var lc = s.TryGetProperty("line_count", out var lcEl) && lcEl.TryGetInt32(out var lcVal) ? lcVal : 0;
                sections.Add(new KnowledgeSectionNode(sid, stitle, preview, lc));
            }
        }

        var outgoing = graphEl.ValueKind == JsonValueKind.Object
            ? ParseEdges(graphEl, "outgoing", "to", "to_kind", "to_type", "to_title")
            : new List<KnowledgeEdge>();
        var incoming = graphEl.ValueKind == JsonValueKind.Object
            ? ParseEdges(graphEl, "incoming", "from", "from_kind", "from_type", "from_title")
            : new List<KnowledgeEdge>();

        var facetEdges = BuildFacetEdgesFromFields(fields);

        return new KnowledgeConceptDetailSnapshot(
            tags,
            fields,
            facetEdges,
            outgoing,
            incoming,
            sectionIds,
            sections);
    }

    static bool IsRecoverableFacetMiss(string message) =>
        message.Contains("outside", StringComparison.OrdinalIgnoreCase)
        || message.Contains("not found", StringComparison.OrdinalIgnoreCase)
        || message.Contains("file_not_found", StringComparison.OrdinalIgnoreCase)
        || message.Contains("concept_not_found", StringComparison.OrdinalIgnoreCase);

    static string DeriveConceptId(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return "";
        var clean = filePath.Replace('\\', '/').TrimStart('/');
        return clean.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            ? clean[..^3]
            : clean;
    }

    static LifecycleStatus ParseStatus(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Enum.TryParse<LifecycleStatus>(raw.Trim(), ignoreCase: true, out var st)
            ? st
            : LifecycleStatus.Unknown;

    static TrustTier ParseTrust(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return TrustTier.Unverified;
        var norm = raw.Trim().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
        return Enum.TryParse<TrustTier>(norm, ignoreCase: true, out var tr)
            ? tr
            : TrustTier.Unverified;
    }

    static BundleEdgeKind ParseEdgeKind(string? raw)
    {
        var parsed = BundleEdgeKindModule.parse(raw);
        return parsed is not null ? parsed.Value : BundleEdgeKind.MarkdownLink;
    }

    static KnowledgeNodeKind ParseNodeKind(string? rawKind, string target, string? nodeType)
    {
        if (!string.IsNullOrWhiteSpace(rawKind)
            && Enum.TryParse<KnowledgeNodeKind>(rawKind.Trim(), ignoreCase: true, out var parsed))
        {
            return parsed;
        }
        if (target.StartsWith("missing:", StringComparison.OrdinalIgnoreCase))
            return KnowledgeNodeKind.Missing;
        if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith("//", StringComparison.Ordinal))
            return KnowledgeNodeKind.External;
        if (nodeType is not null)
            return KnowledgeNodeKind.Concept;
        return KnowledgeNodeKind.Reserved;
    }

    static string[] ExtractStringArray(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return [];
        var list = new List<string>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
                list.Add(s);
        }
        return list.ToArray();
    }

    static List<KnowledgeFieldEntry> ExtractFieldEntries(JsonElement container, string propName)
    {
        var fields = new List<KnowledgeFieldEntry>();
        if (container.TryGetProperty(propName, out var fieldsEl) && fieldsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in fieldsEl.EnumerateObject())
            {
                var (val, kind) = ConvertJsonValue(prop.Value);
                fields.Add(new KnowledgeFieldEntry(prop.Name, val, kind));
            }
        }
        return fields;
    }

    static readonly string[] KnownFacetKeys =
    [
        "type", "status", "trust", "domain", "world", "contour", "layer", "scope", "project", "epistemic"
    ];

    static List<KnowledgeEdge> BuildFacetEdgesFromListItem(
        JsonElement item,
        string type,
        LifecycleStatus status,
        TrustTier trust,
        IReadOnlyList<KnowledgeFieldEntry> fields)
    {
        var edges = new List<KnowledgeEdge>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddFacet(string key, string? val)
        {
            if (string.IsNullOrWhiteSpace(val))
                return;
            var clean = val.Trim();
            var target = $"{key}:{clean}";
            if (seen.Add(target))
                edges.Add(new KnowledgeEdge(target, KnowledgeNodeKind.Facet, BundleEdgeKind.HasFacet, key, null, clean, null));
        }

        AddFacet("type", type);
        AddFacet("status", status.ToString().ToLowerInvariant());
        AddFacet("trust", trust.ToString());

        foreach (var key in KnownFacetKeys)
        {
            if (key is "type" or "status" or "trust")
                continue;
            AddFacet(key, OptStr(item, key));
        }

        AppendFieldFacetEdges(fields, AddFacet);
        return edges;
    }

    static List<KnowledgeEdge> BuildFacetEdgesFromFields(IReadOnlyList<KnowledgeFieldEntry> fields)
    {
        var edges = new List<KnowledgeEdge>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddFacet(string key, string? val)
        {
            if (string.IsNullOrWhiteSpace(val))
                return;
            var clean = val.Trim();
            var target = $"{key}:{clean}";
            if (seen.Add(target))
                edges.Add(new KnowledgeEdge(target, KnowledgeNodeKind.Facet, BundleEdgeKind.HasFacet, key, null, clean, null));
        }

        AppendFieldFacetEdges(fields, AddFacet);
        return edges;
    }

    static void AppendFieldFacetEdges(IReadOnlyList<KnowledgeFieldEntry> fields, Action<string, string?> addFacet)
    {
        foreach (var f in fields)
        {
            var key = f.Key.Trim().ToLowerInvariant();
            if (key is "id" or "path" or "title" or "description" or "tag" or "tags" || key.Contains('.', StringComparison.Ordinal))
                continue;

            if (f.Value is not { } je)
                continue;

            switch (je.ValueKind)
            {
                case JsonValueKind.String:
                    if (je.GetString() is { Length: > 0 and <= 128 } s)
                        addFacet(key, s);
                    break;
                case JsonValueKind.True:
                    addFacet(key, "true");
                    break;
                case JsonValueKind.False:
                    addFacet(key, "false");
                    break;
                case JsonValueKind.Number:
                    addFacet(key, je.GetRawText());
                    break;
                case JsonValueKind.Array:
                    foreach (var item in je.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String
                            && item.GetString() is { Length: > 0 and <= 128 } ls)
                        {
                            addFacet(key, ls);
                        }
                    }
                    break;
            }
        }
    }

    static List<KnowledgeEdge> ParseEdges(
        JsonElement graphEl,
        string arrayProp,
        string targetProp,
        string nodeKindProp,
        string typeProp,
        string titleProp)
    {
        var list = new List<KnowledgeEdge>();
        if (!graphEl.TryGetProperty(arrayProp, out var arrEl) || arrEl.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in arrEl.EnumerateArray())
        {
            var target = OptStr(item, targetProp) ?? "";
            var kind = ParseEdgeKind(OptStr(item, "kind"));
            var field = OptStr(item, "field");
            var nodeType = OptStr(item, typeProp);
            var targetKind = ParseNodeKind(OptStr(item, nodeKindProp), target, nodeType);
            var title = OptStr(item, titleProp);
            var anchor = TryEdgeAnchor(target, targetKind, nodeType);
            list.Add(new KnowledgeEdge(target, targetKind, kind, field, nodeType, title, anchor));
        }

        return list;
    }

    static Anchor? TryEdgeAnchor(string target, KnowledgeNodeKind targetKind, string? nodeType)
    {
        if (string.IsNullOrWhiteSpace(target))
            return null;
        if (targetKind is KnowledgeNodeKind.External or KnowledgeNodeKind.Missing or KnowledgeNodeKind.Facet)
            return null;
        if (targetKind == KnowledgeNodeKind.Concept || nodeType is not null)
        {
            var rel = target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target : target + ".md";
            return Anchor.File(rel);
        }
        if (targetKind == KnowledgeNodeKind.Reserved
            && (target.Contains('/', StringComparison.Ordinal) || target.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
        {
            return Anchor.File(target);
        }
        return null;
    }

    static string? OptStr(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    static (JsonElement? Value, KnowledgeValueKind Kind) ConvertJsonValue(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => (null, KnowledgeValueKind.Null),
        JsonValueKind.String => (el.Clone(), KnowledgeValueKind.String),
        JsonValueKind.True or JsonValueKind.False => (el.Clone(), KnowledgeValueKind.Boolean),
        JsonValueKind.Number => (el.Clone(), KnowledgeValueKind.Number),
        JsonValueKind.Array => (el.Clone(), KnowledgeValueKind.Array),
        JsonValueKind.Object => (el.Clone(), KnowledgeValueKind.Object),
        _ => (el.Clone(), KnowledgeValueKind.String)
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
