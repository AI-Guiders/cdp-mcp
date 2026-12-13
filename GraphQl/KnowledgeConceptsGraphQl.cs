#nullable enable
using System.Globalization;
using System.Text.Json;
using AgentNotes.Modeling;
using Cdp.ScriptableIde;
using HotChocolate;
using HotChocolate.Types;
using OpenKnowledgeFormat;

namespace CdpMcp.GraphQl;

public enum KnowledgeNodeKind
{
    Concept = 0,
    Reserved = 1,
    External = 2,
    Missing = 3,
    Facet = 4
}

public enum KnowledgeValueKind
{
    Null = 0,
    String = 1,
    Number = 2,
    Boolean = 3,
    Array = 4,
    Object = 5
}

internal sealed class LifecycleStatusType : EnumType<LifecycleStatus>
{
    protected override void Configure(IEnumTypeDescriptor<LifecycleStatus> descriptor)
    {
        descriptor.Name("LifecycleStatus");
        descriptor.Description("OKF v0.3 concept lifecycle status.");
    }
}

internal sealed class TrustTierType : EnumType<TrustTier>
{
    protected override void Configure(IEnumTypeDescriptor<TrustTier> descriptor)
    {
        descriptor.Name("TrustTier");
        descriptor.Description("OKF v0.3 trust tier derived from verification events.");
    }
}

internal sealed class BundleEdgeKindType : EnumType<BundleEdgeKind>
{
    protected override void Configure(IEnumTypeDescriptor<BundleEdgeKind> descriptor)
    {
        descriptor.Name("BundleEdgeKind");
        descriptor.Description("Semantic and facet edge labels in the OKF bundle graph G = (V, E, L).");
        descriptor.BindValuesExplicitly();
        descriptor.Value(BundleEdgeKind.MarkdownLink).Name("MARKDOWN_LINK");
        descriptor.Value(BundleEdgeKind.AutoLink).Name("AUTO_LINK");
        descriptor.Value(BundleEdgeKind.FootnoteCitation).Name("FOOTNOTE_CITATION");
        descriptor.Value(BundleEdgeKind.SourceResource).Name("SOURCE_RESOURCE");
        descriptor.Value(BundleEdgeKind.SupersededBy).Name("SUPERSEDED_BY");
        descriptor.Value(BundleEdgeKind.Supersedes).Name("SUPERSEDES");
        descriptor.Value(BundleEdgeKind.ComputationRef).Name("COMPUTATION_REF");
        descriptor.Value(BundleEdgeKind.ExecutorRef).Name("EXECUTOR_REF");
        descriptor.Value(BundleEdgeKind.AttesterRef).Name("ATTESTER_REF");
        descriptor.Value(BundleEdgeKind.DependsOn).Name("DEPENDS_ON");
        descriptor.Value(BundleEdgeKind.RelatedWorld).Name("RELATED_WORLD");
        descriptor.Value(BundleEdgeKind.Implementation).Name("IMPLEMENTATION");
        descriptor.Value(BundleEdgeKind.Parent).Name("PARENT");
        descriptor.Value(BundleEdgeKind.HasFacet).Name("HAS_FACET");
    }
}

internal sealed class KnowledgeNodeKindType : EnumType<KnowledgeNodeKind>
{
    protected override void Configure(IEnumTypeDescriptor<KnowledgeNodeKind> descriptor)
    {
        descriptor.Name("KnowledgeNodeKind");
        descriptor.Description("Vertex sort in the OKF bundle graph G = (V, E, L).");
    }
}

internal sealed class KnowledgeValueKindType : EnumType<KnowledgeValueKind>
{
    protected override void Configure(IEnumTypeDescriptor<KnowledgeValueKind> descriptor)
    {
        descriptor.Name("KnowledgeValueKind");
        descriptor.Description("Runtime JSON/YAML value kind preserved for frontmatter fields.");
    }
}

public sealed class KnowledgeStringFilterInput
{
    public string? Eq { get; set; }
    public string? Neq { get; set; }
    public IReadOnlyList<string>? In { get; set; }
    public IReadOnlyList<string>? NotIn { get; set; }
    public string? Contains { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeLifecycleStatusFilterInput
{
    public LifecycleStatus? Eq { get; set; }
    public LifecycleStatus? Neq { get; set; }
    public IReadOnlyList<LifecycleStatus>? In { get; set; }
    public IReadOnlyList<LifecycleStatus>? NotIn { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeTrustTierFilterInput
{
    public TrustTier? Eq { get; set; }
    public TrustTier? Neq { get; set; }
    public IReadOnlyList<TrustTier>? In { get; set; }
    public IReadOnlyList<TrustTier>? NotIn { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeEdgeFilterInput
{
    public BundleEdgeKind? Kind { get; set; }
    public string? Target { get; set; }
}

public sealed class KnowledgeFieldFilterInput
{
    public string Key { get; set; } = string.Empty;
    public object? Eq { get; set; }
    public object? Neq { get; set; }
    public IReadOnlyList<object?>? In { get; set; }
    public IReadOnlyList<object?>? NotIn { get; set; }
    public string? Contains { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeConceptFilterInput
{
    public IReadOnlyList<KnowledgeConceptFilterInput>? And { get; set; }
    public IReadOnlyList<KnowledgeConceptFilterInput>? Or { get; set; }
    public KnowledgeConceptFilterInput? Not { get; set; }
    public KnowledgeStringFilterInput? Type { get; set; }
    public KnowledgeLifecycleStatusFilterInput? Status { get; set; }
    public KnowledgeTrustTierFilterInput? Trust { get; set; }
    public string? Tag { get; set; }
    public string? Subdir { get; set; }
    public KnowledgeEdgeFilterInput? Edge { get; set; }
    public IReadOnlyList<KnowledgeEdgeFilterInput>? Edges { get; set; }
    public string? ConnectedTo { get; set; }
    public BundleEdgeKind? EdgeKind { get; set; }
    public KnowledgeFieldFilterInput? Field { get; set; }
    public IReadOnlyList<KnowledgeFieldFilterInput>? Fields { get; set; }

    internal JsonElement? ToWhereJsonElement()
    {
        var obj = ToWhereObject();
        return obj.Count == 0 ? null : JsonSerializer.SerializeToElement(obj);
    }

    Dictionary<string, object?> ToWhereObject()
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        var andList = new List<Dictionary<string, object?>>();

        if (And is { Count: > 0 })
        {
            foreach (var item in And)
            {
                if (item is null) continue;
                var child = item.ToWhereObject();
                if (child.Count > 0)
                    andList.Add(child);
            }
        }

        if (Or is { Count: > 0 })
        {
            var orList = new List<Dictionary<string, object?>>();
            foreach (var item in Or)
            {
                if (item is null) continue;
                var child = item.ToWhereObject();
                if (child.Count > 0)
                    orList.Add(child);
            }
            dict["or"] = orList;
        }

        if (Not is not null)
        {
            dict["not"] = Not.ToWhereObject();
        }

        AddStringFilter(dict, "type", Type);
        AddEnumFilter(dict, "status", Status?.Eq, Status?.Neq, Status?.In, Status?.NotIn, Status?.Exists, static s => s.ToString().ToLowerInvariant());
        AddEnumFilter(dict, "trust", Trust?.Eq, Trust?.Neq, Trust?.In, Trust?.NotIn, Trust?.Exists, static t => t.ToString());

        if (!string.IsNullOrWhiteSpace(Tag))
            dict["tag"] = Tag.Trim();
        if (!string.IsNullOrWhiteSpace(Subdir))
            dict["subdir"] = Subdir.Trim();

        var hasTopEdge = !string.IsNullOrWhiteSpace(ConnectedTo) || EdgeKind is not null;
        if (!string.IsNullOrWhiteSpace(ConnectedTo))
            dict["connected_to"] = ConnectedTo.Trim();
        if (EdgeKind is not null)
            dict["edge_kind"] = EdgeKind.ToString();

        if (Edge is not null)
            AddEdgeClause(dict, andList, Edge, ref hasTopEdge);

        if (Edges is { Count: > 0 })
        {
            foreach (var e in Edges)
            {
                if (e is not null)
                    AddEdgeClause(dict, andList, e, ref hasTopEdge);
            }
        }

        if (Field is not null)
            AddFieldClause(andList, Field);

        if (Fields is { Count: > 0 })
        {
            foreach (var f in Fields)
            {
                if (f is not null)
                    AddFieldClause(andList, f);
            }
        }

        if (andList.Count > 0)
            dict["and"] = andList;

        return dict;
    }

    static void AddEdgeClause(
        Dictionary<string, object?> topDict,
        List<Dictionary<string, object?>> andList,
        KnowledgeEdgeFilterInput edge,
        ref bool hasTopEdge)
    {
        if (edge.Kind is null && string.IsNullOrWhiteSpace(edge.Target))
            throw new GraphQLException("edge_filter_empty: KnowledgeEdgeFilterInput requires kind and/or target.");

        if (!hasTopEdge)
        {
            hasTopEdge = true;
            if (!string.IsNullOrWhiteSpace(edge.Target))
                topDict["connected_to"] = edge.Target.Trim();
            if (edge.Kind is not null)
                topDict["edge_kind"] = edge.Kind.ToString();
            return;
        }

        var clause = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(edge.Target))
            clause["connected_to"] = edge.Target.Trim();
        if (edge.Kind is not null)
            clause["edge_kind"] = edge.Kind.ToString();
        andList.Add(clause);
    }

    static void AddStringFilter(Dictionary<string, object?> target, string key, KnowledgeStringFilterInput? filter)
    {
        if (filter is null)
            return;
        var opObj = BuildStringOpObject(filter.Eq, filter.Neq, filter.In, filter.NotIn, filter.Contains, filter.Exists);
        if (opObj.Count > 0)
            target[key] = opObj;
    }

    static void AddEnumFilter<TEnum>(
        Dictionary<string, object?> target,
        string key,
        TEnum? eq,
        TEnum? neq,
        IReadOnlyList<TEnum>? @in,
        IReadOnlyList<TEnum>? notIn,
        bool? exists,
        Func<TEnum, string> format) where TEnum : struct, Enum
    {
        var opObj = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (eq.HasValue)
            opObj["eq"] = format(eq.Value);
        if (neq.HasValue)
            opObj["neq"] = format(neq.Value);
        if (@in is { Count: > 0 })
            opObj["in"] = @in.Select(format).ToArray();
        if (notIn is { Count: > 0 })
            opObj["not_in"] = notIn.Select(format).ToArray();
        if (exists.HasValue)
            opObj["exists"] = exists.Value;
        if (opObj.Count > 0)
            target[key] = opObj;
    }

    static void AddFieldClause(List<Dictionary<string, object?>> andList, KnowledgeFieldFilterInput field)
    {
        if (string.IsNullOrWhiteSpace(field.Key))
            throw new GraphQLException("field_key_required: KnowledgeFieldFilterInput.key must be non-empty.");

        var opObj = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (field.Eq is not null)
            opObj["eq"] = FormatFilterScalar(field.Eq, "eq");
        if (field.Neq is not null)
            opObj["neq"] = FormatFilterScalar(field.Neq, "neq");
        if (field.In is { Count: > 0 })
            opObj["in"] = field.In
                .Where(static x => x is not null)
                .Select(static x => FormatFilterScalar(x, "in"))
                .Where(static x => x is not null)
                .ToArray();
        if (field.NotIn is { Count: > 0 })
            opObj["not_in"] = field.NotIn
                .Where(static x => x is not null)
                .Select(static x => FormatFilterScalar(x, "notIn"))
                .Where(static x => x is not null)
                .ToArray();
        if (!string.IsNullOrWhiteSpace(field.Contains))
            opObj["contains"] = field.Contains.Trim();
        if (field.Exists.HasValue)
            opObj["exists"] = field.Exists.Value;

        if (opObj.Count == 0)
            throw new GraphQLException($"field_op_required: field '{field.Key}' must specify eq, neq, in, notIn, contains, or exists.");

        andList.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [field.Key.Trim()] = opObj
        });
    }

    static object? FormatFilterScalar(object? value, string opName) => value switch
    {
        null => null,
        string s => s.Trim(),
        bool b => b,
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
        JsonElement je => je.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => je.GetString()?.Trim(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => je.TryGetInt64(out var l) ? l : je.GetDouble(),
            _ => throw new GraphQLException($"field_{opName}_scalar_required: expected scalar value, got {je.ValueKind}.")
        },
        _ => value.ToString()?.Trim()
    };

    static Dictionary<string, object?> BuildStringOpObject(
        string? eq,
        string? neq,
        IReadOnlyList<string>? @in,
        IReadOnlyList<string>? notIn,
        string? contains,
        bool? exists)
    {
        var op = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(eq))
            op["eq"] = eq.Trim();
        if (!string.IsNullOrWhiteSpace(neq))
            op["neq"] = neq.Trim();
        if (@in is { Count: > 0 })
            op["in"] = @in.Where(static x => !string.IsNullOrWhiteSpace(x)).Select(static x => x.Trim()).ToArray();
        if (notIn is { Count: > 0 })
            op["not_in"] = notIn.Where(static x => !string.IsNullOrWhiteSpace(x)).Select(static x => x.Trim()).ToArray();
        if (!string.IsNullOrWhiteSpace(contains))
            op["contains"] = contains.Trim();
        if (exists.HasValue)
            op["exists"] = exists.Value;
        return op;
    }
}

public sealed class KnowledgeFieldEntry
{
    public KnowledgeFieldEntry(string key, JsonElement? value, KnowledgeValueKind valueKind)
    {
        Key = key;
        Value = value;
        ValueKind = valueKind;
    }

    public string Key { get; }
    public JsonElement? Value { get; }
    public KnowledgeValueKind ValueKind { get; }
}

public sealed class KnowledgeSectionNode
{
    public KnowledgeSectionNode(string id, string? title, string? preview, int lineCount)
    {
        Id = id;
        Title = title;
        Preview = preview;
        LineCount = lineCount;
    }

    public string Id { get; }
    public string? Title { get; }
    public string? Preview { get; }
    public int LineCount { get; }
}

public sealed class KnowledgeEdge
{
    public KnowledgeEdge(
        string target,
        KnowledgeNodeKind targetKind,
        BundleEdgeKind kind,
        string? field,
        string? targetType,
        string? title,
        Anchor? anchor)
    {
        Target = target;
        TargetKind = targetKind;
        Kind = kind;
        Field = field;
        TargetType = targetType;
        Title = title;
        Anchor = anchor;
    }

    public string Target { get; }
    public KnowledgeNodeKind TargetKind { get; }
    public BundleEdgeKind Kind { get; }
    public string? Field { get; }
    public string? TargetType { get; }
    public string? Title { get; }
    public Anchor? Anchor { get; }
}

internal sealed record KnowledgeConceptDetailSnapshot(
    IReadOnlyList<string> Tags,
    IReadOnlyList<KnowledgeFieldEntry> Fields,
    IReadOnlyList<KnowledgeEdge> FacetEdges,
    IReadOnlyList<KnowledgeEdge> SemanticOutgoing,
    IReadOnlyList<KnowledgeEdge> SemanticIncoming,
    IReadOnlyList<string> SectionIds,
    IReadOnlyList<KnowledgeSectionNode> Sections);

public sealed class KnowledgeConcept
{
    readonly Func<CancellationToken, Task<KnowledgeConceptDetailSnapshot>>? _detailLoader;
    readonly SemaphoreSlim _gate = new(1, 1);
    KnowledgeConceptDetailSnapshot? _loadedDetail;

    IReadOnlyList<string> _tags;
    IReadOnlyList<KnowledgeFieldEntry> _fields;
    IReadOnlyList<KnowledgeEdge> _facetEdges;
    IReadOnlyList<KnowledgeEdge>? _semanticOutgoing;
    IReadOnlyList<KnowledgeEdge>? _semanticIncoming;
    IReadOnlyList<string>? _sectionIds;
    IReadOnlyList<KnowledgeSectionNode>? _sections;

    internal KnowledgeConcept(
        string id,
        string path,
        string facet,
        string type,
        string title,
        string? description,
        LifecycleStatus status,
        TrustTier trust,
        IReadOnlyList<string> tags,
        int outDegree,
        int inDegree,
        IReadOnlyList<KnowledgeFieldEntry> fields,
        IReadOnlyList<KnowledgeEdge> facetEdges,
        Anchor anchor,
        IReadOnlyList<KnowledgeEdge>? semanticOutgoing = null,
        IReadOnlyList<KnowledgeEdge>? semanticIncoming = null,
        IReadOnlyList<string>? sectionIds = null,
        IReadOnlyList<KnowledgeSectionNode>? sections = null,
        Func<CancellationToken, Task<KnowledgeConceptDetailSnapshot>>? detailLoader = null)
    {
        Id = id;
        Path = path;
        Facet = facet;
        Type = type;
        Title = title;
        Description = description;
        Status = status;
        Trust = trust;
        _tags = tags;
        OutDegree = outDegree;
        InDegree = inDegree;
        _fields = fields;
        _facetEdges = facetEdges;
        Anchor = anchor;
        _semanticOutgoing = semanticOutgoing;
        _semanticIncoming = semanticIncoming;
        _sectionIds = sectionIds;
        _sections = sections;
        _detailLoader = detailLoader;
    }

    public string Id { get; }
    public string Path { get; }
    public string Facet { get; }
    public string Type { get; }
    public string Title { get; }
    public string? Description { get; }
    public LifecycleStatus Status { get; }
    public TrustTier Trust { get; }
    public int OutDegree { get; }
    public int InDegree { get; }
    public Anchor Anchor { get; }

    public IReadOnlyList<string> Tags => _tags;
    public IReadOnlyList<KnowledgeFieldEntry> Fields => _fields;

    public JsonElement? GetField(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;
        foreach (var entry in _fields)
        {
            if (entry.Key.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase))
                return entry.Value;
        }
        return null;
    }

    public async Task<IReadOnlyList<KnowledgeEdge>> GetOutgoingAsync(
        bool includeFacets = false,
        IReadOnlyList<BundleEdgeKind>? kinds = null,
        CancellationToken ct = default)
    {
        var kindSet = kinds is { Count: > 0 } ? new HashSet<BundleEdgeKind>(kinds) : null;
        var wantsFacets = includeFacets || (kindSet is not null && kindSet.Contains(BundleEdgeKind.HasFacet));
        var wantsSemantic = kindSet is null || kindSet.Any(static k => k != BundleEdgeKind.HasFacet);

        if (wantsSemantic && _semanticOutgoing is null && OutDegree > 0)
            await EnsureDetailAsync(ct).ConfigureAwait(false);

        var result = new List<KnowledgeEdge>();
        if (wantsSemantic && _semanticOutgoing is not null)
        {
            foreach (var e in _semanticOutgoing)
            {
                if (kindSet is null || kindSet.Contains(e.Kind))
                    result.Add(e);
            }
        }

        if (wantsFacets)
        {
            foreach (var e in _facetEdges)
            {
                if (kindSet is null || kindSet.Contains(e.Kind))
                    result.Add(e);
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<KnowledgeEdge>> GetIncomingAsync(
        IReadOnlyList<BundleEdgeKind>? kinds = null,
        CancellationToken ct = default)
    {
        if (_semanticIncoming is null && InDegree > 0)
            await EnsureDetailAsync(ct).ConfigureAwait(false);

        if (_semanticIncoming is null)
            return [];

        if (kinds is not { Count: > 0 })
            return _semanticIncoming;

        var kindSet = new HashSet<BundleEdgeKind>(kinds);
        return _semanticIncoming.Where(e => kindSet.Contains(e.Kind)).ToArray();
    }

    public async Task<IReadOnlyList<string>> GetSectionIdsAsync(CancellationToken ct = default)
    {
        if (_sectionIds is null)
            await EnsureDetailAsync(ct).ConfigureAwait(false);
        return _sectionIds ?? [];
    }

    public async Task<IReadOnlyList<KnowledgeSectionNode>> GetSectionsAsync(CancellationToken ct = default)
    {
        if (_sections is null)
            await EnsureDetailAsync(ct).ConfigureAwait(false);
        return _sections ?? [];
    }

    async Task EnsureDetailAsync(CancellationToken ct)
    {
        if (_loadedDetail is not null || _detailLoader is null)
            return;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_loadedDetail is not null)
                return;

            var snap = await _detailLoader(ct).ConfigureAwait(false);
            _loadedDetail = snap;
            if (_tags.Count == 0 && snap.Tags.Count > 0)
                _tags = snap.Tags;
            if (_fields.Count == 0 && snap.Fields.Count > 0)
                _fields = snap.Fields;
            if (snap.FacetEdges.Count > _facetEdges.Count)
                _facetEdges = snap.FacetEdges;
            _semanticOutgoing = snap.SemanticOutgoing;
            _semanticIncoming = snap.SemanticIncoming;
            _sectionIds = snap.SectionIds;
            _sections = snap.Sections;
        }
        finally
        {
            _gate.Release();
        }
    }
}

public sealed class KnowledgeConceptConnection
{
    public KnowledgeConceptConnection(
        int totalCount,
        int returned,
        string? cache,
        string facet,
        IReadOnlyList<KnowledgeConcept> nodes)
    {
        TotalCount = totalCount;
        Returned = returned;
        Cache = cache;
        Facet = facet;
        Nodes = nodes;
    }

    public int TotalCount { get; }
    public int Returned { get; }
    public string? Cache { get; }
    public string Facet { get; }
    public IReadOnlyList<KnowledgeConcept> Nodes { get; }
}

internal sealed class KnowledgeStringFilterInputType : InputObjectType<KnowledgeStringFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeStringFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeStringFilterInput");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Eq).Name("eq").Type<StringType>();
        descriptor.Field(x => x.Neq).Name("neq").Type<StringType>();
        descriptor.Field(x => x.In).Name("in").Type<ListType<NonNullType<StringType>>>();
        descriptor.Field(x => x.NotIn).Name("notIn").Type<ListType<NonNullType<StringType>>>();
        descriptor.Field(x => x.Contains).Name("contains").Type<StringType>();
        descriptor.Field(x => x.Exists).Name("exists").Type<BooleanType>();
    }
}

internal sealed class KnowledgeLifecycleStatusFilterInputType : InputObjectType<KnowledgeLifecycleStatusFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeLifecycleStatusFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeLifecycleStatusFilterInput");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Eq).Name("eq").Type<LifecycleStatusType>();
        descriptor.Field(x => x.Neq).Name("neq").Type<LifecycleStatusType>();
        descriptor.Field(x => x.In).Name("in").Type<ListType<NonNullType<LifecycleStatusType>>>();
        descriptor.Field(x => x.NotIn).Name("notIn").Type<ListType<NonNullType<LifecycleStatusType>>>();
        descriptor.Field(x => x.Exists).Name("exists").Type<BooleanType>();
    }
}

internal sealed class KnowledgeTrustTierFilterInputType : InputObjectType<KnowledgeTrustTierFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeTrustTierFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeTrustTierFilterInput");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Eq).Name("eq").Type<TrustTierType>();
        descriptor.Field(x => x.Neq).Name("neq").Type<TrustTierType>();
        descriptor.Field(x => x.In).Name("in").Type<ListType<NonNullType<TrustTierType>>>();
        descriptor.Field(x => x.NotIn).Name("notIn").Type<ListType<NonNullType<TrustTierType>>>();
        descriptor.Field(x => x.Exists).Name("exists").Type<BooleanType>();
    }
}

internal sealed class KnowledgeEdgeFilterInputType : InputObjectType<KnowledgeEdgeFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeEdgeFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeEdgeFilterInput");
        descriptor.Description("Filter concepts by labeled edge (kind and/or target node id in G = (V, E, L)).");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Kind).Name("kind").Type<BundleEdgeKindType>();
        descriptor.Field(x => x.Target).Name("target").Type<StringType>();
    }
}

internal sealed class KnowledgeFieldFilterInputType : InputObjectType<KnowledgeFieldFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeFieldFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeFieldFilterInput");
        descriptor.Description("Typed filter over any frontmatter YAML key (scalars keep string/bool/number types).");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Key).Name("key").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Eq).Name("eq").Type<AnyType>();
        descriptor.Field(x => x.Neq).Name("neq").Type<AnyType>();
        descriptor.Field(x => x.In).Name("in").Type<ListType<NonNullType<AnyType>>>();
        descriptor.Field(x => x.NotIn).Name("notIn").Type<ListType<NonNullType<AnyType>>>();
        descriptor.Field(x => x.Contains).Name("contains").Type<StringType>();
        descriptor.Field(x => x.Exists).Name("exists").Type<BooleanType>();
    }
}

internal sealed class KnowledgeConceptFilterInputType : InputObjectType<KnowledgeConceptFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeConceptFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeConceptFilterInput");
        descriptor.Description("Recursive boolean filter over the OKF bundle graph G = (V, E, L): core OKF attributes, labeled edges, and arbitrary YAML fields.");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.And).Name("and").Type<ListType<NonNullType<KnowledgeConceptFilterInputType>>>();
        descriptor.Field(x => x.Or).Name("or").Type<ListType<NonNullType<KnowledgeConceptFilterInputType>>>();
        descriptor.Field(x => x.Not).Name("not").Type<KnowledgeConceptFilterInputType>();
        descriptor.Field(x => x.Type).Name("type").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Status).Name("status").Type<KnowledgeLifecycleStatusFilterInputType>();
        descriptor.Field(x => x.Trust).Name("trust").Type<KnowledgeTrustTierFilterInputType>();
        descriptor.Field(x => x.Tag).Name("tag").Type<StringType>();
        descriptor.Field(x => x.Subdir).Name("subdir").Type<StringType>();
        descriptor.Field(x => x.Edge).Name("edge").Type<KnowledgeEdgeFilterInputType>();
        descriptor.Field(x => x.Edges).Name("edges").Type<ListType<NonNullType<KnowledgeEdgeFilterInputType>>>();
        descriptor.Field(x => x.ConnectedTo).Name("connectedTo").Type<StringType>();
        descriptor.Field(x => x.EdgeKind).Name("edgeKind").Type<BundleEdgeKindType>();
        descriptor.Field(x => x.Field).Name("field").Type<KnowledgeFieldFilterInputType>();
        descriptor.Field(x => x.Fields).Name("fields").Type<ListType<NonNullType<KnowledgeFieldFilterInputType>>>();
    }
}

internal sealed class KnowledgeFieldEntryType : ObjectType<KnowledgeFieldEntry>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeFieldEntry> descriptor)
    {
        descriptor.Name("KnowledgeFieldEntry");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Key).Name("key").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Value).Name("value").Type<AnyType>();
        descriptor.Field(x => x.ValueKind).Name("valueKind").Type<NonNullType<KnowledgeValueKindType>>();
    }
}

internal sealed class KnowledgeSectionNodeType : ObjectType<KnowledgeSectionNode>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeSectionNode> descriptor)
    {
        descriptor.Name("KnowledgeSectionNode");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Id).Name("id").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Title).Name("title").Type<StringType>();
        descriptor.Field(x => x.Preview).Name("preview").Type<StringType>();
        descriptor.Field(x => x.LineCount).Name("lineCount").Type<NonNullType<IntType>>();
    }
}

internal sealed class KnowledgeEdgeType : ObjectType<KnowledgeEdge>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeEdge> descriptor)
    {
        descriptor.Name("KnowledgeEdge");
        descriptor.Description("Labeled directed edge in the OKF bundle graph G = (V, E, L).");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Target).Name("target").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.TargetKind).Name("targetKind").Type<NonNullType<KnowledgeNodeKindType>>();
        descriptor.Field(x => x.Kind).Name("kind").Type<NonNullType<BundleEdgeKindType>>();
        descriptor.Field(x => x.Field).Name("field").Type<StringType>();
        descriptor.Field(x => x.TargetType).Name("targetType").Type<StringType>();
        descriptor.Field(x => x.Title).Name("title").Type<StringType>();
        descriptor.Field(x => x.Anchor).Name("anchor").Type<AnchorType>();
    }
}

internal sealed class KnowledgeConceptType : ObjectType<KnowledgeConcept>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeConcept> descriptor)
    {
        descriptor.Name("KnowledgeConcept");
        descriptor.Description("Unified OKF bundle vertex in G = (V, E, L) with typed fields, labeled edges, and on-demand sections.");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Id).Name("id").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Path).Name("path").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Facet).Name("facet").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Type).Name("type").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Title).Name("title").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Description).Name("description").Type<StringType>();
        descriptor.Field(x => x.Status).Name("status").Type<NonNullType<LifecycleStatusType>>();
        descriptor.Field(x => x.Trust).Name("trust").Type<NonNullType<TrustTierType>>();
        descriptor.Field(x => x.Tags).Name("tags").Type<NonNullType<ListType<NonNullType<StringType>>>>();
        descriptor.Field(x => x.OutDegree).Name("outDegree").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.InDegree).Name("inDegree").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.Fields).Name("fields").Type<NonNullType<ListType<NonNullType<KnowledgeFieldEntryType>>>>();

        descriptor
            .Field("field")
            .Description("Direct lookup of a typed frontmatter field value by key.")
            .Argument("key", a => a.Type<NonNullType<StringType>>())
            .Type<AnyType>()
            .Resolve(ctx => ctx.Parent<KnowledgeConcept>().GetField(ctx.ArgumentValue<string>("key")));

        descriptor
            .Field("outgoing")
            .Description("Outgoing labeled edges from this concept (semantic edges by default; includeFacets=true includes HasFacet label edges).")
            .Argument("includeFacets", a => a.Type<BooleanType>().DefaultValue(false))
            .Argument("kinds", a => a.Type<ListType<NonNullType<BundleEdgeKindType>>>())
            .Type<NonNullType<ListType<NonNullType<KnowledgeEdgeType>>>>()
            .Resolve(ctx => ctx.Parent<KnowledgeConcept>().GetOutgoingAsync(
                ctx.ArgumentValue<bool>("includeFacets"),
                ctx.ArgumentValue<IReadOnlyList<BundleEdgeKind>?>("kinds"),
                ctx.RequestAborted));

        descriptor
            .Field("incoming")
            .Description("Incoming labeled semantic edges targeting this concept.")
            .Argument("kinds", a => a.Type<ListType<NonNullType<BundleEdgeKindType>>>())
            .Type<NonNullType<ListType<NonNullType<KnowledgeEdgeType>>>>()
            .Resolve(ctx => ctx.Parent<KnowledgeConcept>().GetIncomingAsync(
                ctx.ArgumentValue<IReadOnlyList<BundleEdgeKind>?>("kinds"),
                ctx.RequestAborted));

        descriptor
            .Field("sectionIds")
            .Type<NonNullType<ListType<NonNullType<StringType>>>>()
            .Resolve(ctx => ctx.Parent<KnowledgeConcept>().GetSectionIdsAsync(ctx.RequestAborted));

        descriptor
            .Field("sections")
            .Type<NonNullType<ListType<NonNullType<KnowledgeSectionNodeType>>>>()
            .Resolve(ctx => ctx.Parent<KnowledgeConcept>().GetSectionsAsync(ctx.RequestAborted));

        descriptor.Field(x => x.Anchor).Name("anchor").Type<NonNullType<AnchorType>>();
    }
}

internal sealed class KnowledgeConceptConnectionType : ObjectType<KnowledgeConceptConnection>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeConceptConnection> descriptor)
    {
        descriptor.Name("KnowledgeConceptConnection");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.TotalCount).Name("totalCount").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.Returned).Name("returned").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.Cache).Name("cache").Type<StringType>();
        descriptor.Field(x => x.Facet).Name("facet").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Nodes).Name("nodes").Type<NonNullType<ListType<NonNullType<KnowledgeConceptType>>>>();
    }
}
