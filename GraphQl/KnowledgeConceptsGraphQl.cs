#nullable enable
using System.Text.Json;
using Cdp.ScriptableIde;
using HotChocolate;
using HotChocolate.Types;

namespace CdpMcp.GraphQl;

public sealed class KnowledgeStringFilterInput
{
    public string? Eq { get; set; }
    public string? Neq { get; set; }
    public IReadOnlyList<string>? In { get; set; }
    public IReadOnlyList<string>? NotIn { get; set; }
    public string? Contains { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeFieldFilterInput
{
    public string Key { get; set; } = string.Empty;
    public string? Eq { get; set; }
    public string? Neq { get; set; }
    public IReadOnlyList<string>? In { get; set; }
    public IReadOnlyList<string>? NotIn { get; set; }
    public string? Contains { get; set; }
    public bool? Exists { get; set; }
}

public sealed class KnowledgeConceptFilterInput
{
    public IReadOnlyList<KnowledgeConceptFilterInput>? And { get; set; }
    public IReadOnlyList<KnowledgeConceptFilterInput>? Or { get; set; }
    public KnowledgeConceptFilterInput? Not { get; set; }
    public KnowledgeStringFilterInput? Type { get; set; }
    public KnowledgeStringFilterInput? Status { get; set; }
    public KnowledgeStringFilterInput? Domain { get; set; }
    public KnowledgeStringFilterInput? World { get; set; }
    public KnowledgeStringFilterInput? Contour { get; set; }
    public KnowledgeStringFilterInput? Layer { get; set; }
    public KnowledgeStringFilterInput? Scope { get; set; }
    public KnowledgeStringFilterInput? Project { get; set; }
    public KnowledgeStringFilterInput? Trust { get; set; }
    public KnowledgeStringFilterInput? Epistemic { get; set; }
    public string? Tag { get; set; }
    public string? ConnectedTo { get; set; }
    public string? EdgeKind { get; set; }
    public string? Subdir { get; set; }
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
        AddStringFilter(dict, "status", Status);
        AddStringFilter(dict, "domain", Domain);
        AddStringFilter(dict, "world", World);
        AddStringFilter(dict, "contour", Contour);
        AddStringFilter(dict, "layer", Layer);
        AddStringFilter(dict, "scope", Scope);
        AddStringFilter(dict, "project", Project);
        AddStringFilter(dict, "trust", Trust);
        AddStringFilter(dict, "epistemic", Epistemic);

        if (!string.IsNullOrWhiteSpace(Tag))
            dict["tag"] = Tag.Trim();
        if (!string.IsNullOrWhiteSpace(ConnectedTo))
            dict["connected_to"] = ConnectedTo.Trim();
        if (!string.IsNullOrWhiteSpace(EdgeKind))
            dict["edge_kind"] = EdgeKind.Trim();
        if (!string.IsNullOrWhiteSpace(Subdir))
            dict["subdir"] = Subdir.Trim();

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

    static void AddStringFilter(Dictionary<string, object?> target, string key, KnowledgeStringFilterInput? filter)
    {
        if (filter is null)
            return;
        var opObj = BuildOpObject(filter.Eq, filter.Neq, filter.In, filter.NotIn, filter.Contains, filter.Exists);
        if (opObj.Count > 0)
            target[key] = opObj;
    }

    static void AddFieldClause(List<Dictionary<string, object?>> andList, KnowledgeFieldFilterInput field)
    {
        if (string.IsNullOrWhiteSpace(field.Key))
            throw new GraphQLException("field_key_required: KnowledgeFieldFilterInput.key must be non-empty.");
        var opObj = BuildOpObject(field.Eq, field.Neq, field.In, field.NotIn, field.Contains, field.Exists);
        if (opObj.Count == 0)
            throw new GraphQLException($"field_op_required: field '{field.Key}' must specify eq, neq, in, notIn, contains, or exists.");
        andList.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [field.Key.Trim()] = opObj
        });
    }

    static Dictionary<string, object?> BuildOpObject(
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
    public KnowledgeFieldEntry(string key, string? value)
    {
        Key = key;
        Value = value;
    }

    public string Key { get; }
    public string? Value { get; }
}

public sealed class KnowledgeConceptNode
{
    public KnowledgeConceptNode(
        string id,
        string path,
        string type,
        string title,
        string? description,
        string status,
        string trust,
        string? contour,
        string? domain,
        string? world,
        string? layer,
        string? scope,
        string? project,
        string? epistemic,
        int outDegree,
        int inDegree,
        IReadOnlyList<KnowledgeFieldEntry> fields,
        Anchor anchor)
    {
        Id = id;
        Path = path;
        Type = type;
        Title = title;
        Description = description;
        Status = status;
        Trust = trust;
        Contour = contour;
        Domain = domain;
        World = world;
        Layer = layer;
        Scope = scope;
        Project = project;
        Epistemic = epistemic;
        OutDegree = outDegree;
        InDegree = inDegree;
        Fields = fields;
        Anchor = anchor;
    }

    public string Id { get; }
    public string Path { get; }
    public string Type { get; }
    public string Title { get; }
    public string? Description { get; }
    public string Status { get; }
    public string Trust { get; }
    public string? Contour { get; }
    public string? Domain { get; }
    public string? World { get; }
    public string? Layer { get; }
    public string? Scope { get; }
    public string? Project { get; }
    public string? Epistemic { get; }
    public int OutDegree { get; }
    public int InDegree { get; }
    public IReadOnlyList<KnowledgeFieldEntry> Fields { get; }
    public Anchor Anchor { get; }
}

public sealed class KnowledgeConceptConnection
{
    public KnowledgeConceptConnection(
        int totalCount,
        int returned,
        string? cache,
        string facet,
        IReadOnlyList<KnowledgeConceptNode> nodes)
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
    public IReadOnlyList<KnowledgeConceptNode> Nodes { get; }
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

internal sealed class KnowledgeFieldFilterInputType : InputObjectType<KnowledgeFieldFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeFieldFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeFieldFilterInput");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Key).Name("key").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Eq).Name("eq").Type<StringType>();
        descriptor.Field(x => x.Neq).Name("neq").Type<StringType>();
        descriptor.Field(x => x.In).Name("in").Type<ListType<NonNullType<StringType>>>();
        descriptor.Field(x => x.NotIn).Name("notIn").Type<ListType<NonNullType<StringType>>>();
        descriptor.Field(x => x.Contains).Name("contains").Type<StringType>();
        descriptor.Field(x => x.Exists).Name("exists").Type<BooleanType>();
    }
}

internal sealed class KnowledgeConceptFilterInputType : InputObjectType<KnowledgeConceptFilterInput>
{
    protected override void Configure(IInputObjectTypeDescriptor<KnowledgeConceptFilterInput> descriptor)
    {
        descriptor.Name("KnowledgeConceptFilterInput");
        descriptor.Description("Recursive boolean filter over OKF concepts, arbitrary YAML fields, tags, and graph edges.");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.And).Name("and").Type<ListType<NonNullType<KnowledgeConceptFilterInputType>>>();
        descriptor.Field(x => x.Or).Name("or").Type<ListType<NonNullType<KnowledgeConceptFilterInputType>>>();
        descriptor.Field(x => x.Not).Name("not").Type<KnowledgeConceptFilterInputType>();
        descriptor.Field(x => x.Type).Name("type").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Status).Name("status").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Domain).Name("domain").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.World).Name("world").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Contour).Name("contour").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Layer).Name("layer").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Scope).Name("scope").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Project).Name("project").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Trust).Name("trust").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Epistemic).Name("epistemic").Type<KnowledgeStringFilterInputType>();
        descriptor.Field(x => x.Tag).Name("tag").Type<StringType>();
        descriptor.Field(x => x.ConnectedTo).Name("connectedTo").Type<StringType>();
        descriptor.Field(x => x.EdgeKind).Name("edgeKind").Type<StringType>();
        descriptor.Field(x => x.Subdir).Name("subdir").Type<StringType>();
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
        descriptor.Field(x => x.Value).Name("value").Type<StringType>();
    }
}

internal sealed class KnowledgeConceptNodeType : ObjectType<KnowledgeConceptNode>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeConceptNode> descriptor)
    {
        descriptor.Name("KnowledgeConceptNode");
        descriptor.BindFieldsExplicitly();

        descriptor.Field(x => x.Id).Name("id").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Path).Name("path").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Type).Name("type").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Title).Name("title").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Description).Name("description").Type<StringType>();
        descriptor.Field(x => x.Status).Name("status").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Trust).Name("trust").Type<NonNullType<StringType>>();
        descriptor.Field(x => x.Contour).Name("contour").Type<StringType>();
        descriptor.Field(x => x.Domain).Name("domain").Type<StringType>();
        descriptor.Field(x => x.World).Name("world").Type<StringType>();
        descriptor.Field(x => x.Layer).Name("layer").Type<StringType>();
        descriptor.Field(x => x.Scope).Name("scope").Type<StringType>();
        descriptor.Field(x => x.Project).Name("project").Type<StringType>();
        descriptor.Field(x => x.Epistemic).Name("epistemic").Type<StringType>();
        descriptor.Field(x => x.OutDegree).Name("outDegree").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.InDegree).Name("inDegree").Type<NonNullType<IntType>>();
        descriptor.Field(x => x.Fields).Name("fields").Type<NonNullType<ListType<NonNullType<KnowledgeFieldEntryType>>>>();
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
        descriptor.Field(x => x.Nodes).Name("nodes").Type<NonNullType<ListType<NonNullType<KnowledgeConceptNodeType>>>>();
    }
}
