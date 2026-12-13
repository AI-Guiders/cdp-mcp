#nullable enable
using HotChocolate.Types;

namespace CdpMcp.GraphQl;

/// <summary>Nested knowledge read — BindFieldsExplicitly (HC 16).</summary>
internal sealed class KnowledgeReadQueryType : ObjectType<KnowledgeReadQuery>
{
    protected override void Configure(IObjectTypeDescriptor<KnowledgeReadQuery> descriptor)
    {
        descriptor.Name("Knowledge");
        descriptor.BindFieldsExplicitly();

        descriptor
            .Field("recall")
            .Argument("query", a => a.Type<NonNullType<StringType>>())
            .Argument("layer", a => a.Type<StringType>())
            .Argument("first", a => a.Type<IntType>().DefaultValue(15))
            .Type<ObjectType<KnowledgeRecallResult>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Recall(
                    ctx.ArgumentValue<string>("query"),
                    ctx.ArgumentValue<string?>("layer"),
                    ctx.ArgumentValue<int>("first"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("tags")
            .Argument("query", a => a.Type<StringType>())
            .Argument("mode", a => a.Type<StringType>().DefaultValue("inventory"))
            .Argument("tag", a => a.Type<StringType>())
            .Argument("subdir", a => a.Type<StringType>())
            .Argument("limit", a => a.Type<IntType>().DefaultValue(50))
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Tags(
                    ctx.ArgumentValue<string?>("query"),
                    ctx.ArgumentValue<string>("mode"),
                    ctx.ArgumentValue<string?>("tag"),
                    ctx.ArgumentValue<string?>("subdir"),
                    ctx.ArgumentValue<int>("limit"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("read")
            .Description("Legacy raw JSON wrapper over memory_world_kb_get; prefer knowledge.concept.")
            .Argument("path", a => a.Type<NonNullType<StringType>>())
            .Argument("mode", a => a.Type<StringType>().DefaultValue("full"))
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Read(
                    ctx.ArgumentValue<string>("path"),
                    ctx.ArgumentValue<string>("mode"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("list")
            .Description("Legacy raw JSON wrapper over memory_world_kb_list; prefer knowledge.concepts.")
            .Argument("subdir", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.List(
                    ctx.ArgumentValue<string?>("subdir"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("concepts")
            .Description("Typed OKF bundle graph query with recursive boolean where-filter over G = (V, E, L). facet: world | project | skill | all.")
            .Argument("where", a => a.Type<KnowledgeConceptFilterInputType>())
            .Argument("query", a => a.Type<StringType>())
            .Argument("subdir", a => a.Type<StringType>())
            .Argument("facet", a => a.Type<StringType>().DefaultValue("world"))
            .Argument("includeFields", a => a.Type<BooleanType>().DefaultValue(false))
            .Argument("first", a => a.Type<IntType>().DefaultValue(50))
            .Type<NonNullType<KnowledgeConceptConnectionType>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                var nodesSel = ctx.Select("nodes");
                var includeFields = ctx.ArgumentValue<bool>("includeFields")
                    || nodesSel.IsSelected("fields")
                    || nodesSel.IsSelected("field")
                    || nodesSel.IsSelected("outgoing");
                return await parent.Concepts(
                    ctx.ArgumentValue<KnowledgeConceptFilterInput?>("where"),
                    ctx.ArgumentValue<string?>("query"),
                    ctx.ArgumentValue<string?>("subdir"),
                    ctx.ArgumentValue<string>("facet"),
                    includeFields,
                    ctx.ArgumentValue<int>("first"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("concept")
            .Description("Single OKF concept vertex in G = (V, E, L) with typed fields, labeled edges, and sections. facet: world | project | skill | all.")
            .Argument("path", a => a.Type<StringType>())
            .Argument("id", a => a.Type<StringType>())
            .Argument("facet", a => a.Type<StringType>().DefaultValue("world"))
            .Argument("previewLines", a => a.Type<IntType>().DefaultValue(5))
            .Type<NonNullType<KnowledgeConceptType>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Concept(
                    ctx.ArgumentValue<string?>("path"),
                    ctx.ArgumentValue<string?>("id"),
                    ctx.ArgumentValue<string>("facet"),
                    ctx.ArgumentValue<int>("previewLines"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("definition")
            .Argument("definitionId", a => a.Type<NonNullType<StringType>>())
            .Argument("packId", a => a.Type<StringType>())
            .Argument("packPath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Definition(
                    ctx.ArgumentValue<string>("definitionId"),
                    ctx.ArgumentValue<string?>("packId"),
                    ctx.ArgumentValue<string?>("packPath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("procedure")
            .Argument("procedureId", a => a.Type<StringType>())
            .Argument("packId", a => a.Type<StringType>())
            .Argument("packPath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Procedure(
                    ctx.ArgumentValue<string?>("procedureId"),
                    ctx.ArgumentValue<string?>("packId"),
                    ctx.ArgumentValue<string?>("packPath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("process")
            .Argument("processId", a => a.Type<StringType>())
            .Argument("packId", a => a.Type<StringType>())
            .Argument("packPath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Process(
                    ctx.ArgumentValue<string?>("processId"),
                    ctx.ArgumentValue<string?>("packId"),
                    ctx.ArgumentValue<string?>("packPath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("packs")
            .Argument("packId", a => a.Type<StringType>())
            .Argument("packPath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.Packs(
                    ctx.ArgumentValue<string?>("packId"),
                    ctx.ArgumentValue<string?>("packPath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("radiusGate")
            .Argument("deltaRadius", a => a.Type<NonNullType<FloatType>>())
            .Argument("openHypothesisCount", a => a.Type<IntType>())
            .Argument("claim", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.RadiusGate(
                    ctx.ArgumentValue<double>("deltaRadius"),
                    ctx.ArgumentValue<int?>("openHypothesisCount"),
                    ctx.ArgumentValue<string?>("claim"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("hotContext")
            .Description("L0/L1 hot agent-notes slice (memory_session read_hot_context). workspacePath optional — defaults to session projectRoot/scmRoot after cdp_open.")
            .Argument("activeScope", a => a.Type<StringType>())
            .Argument("workspacePath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.HotContext(
                    ctx.ArgumentValue<string?>("activeScope"),
                    ctx.ArgumentValue<string?>("workspacePath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });

        descriptor
            .Field("routeContext")
            .Description("Router-first section pack from agent-notes (memory_session route_context).")
            .Argument("query", a => a.Type<NonNullType<StringType>>())
            .Argument("activeScope", a => a.Type<StringType>())
            .Argument("maxSections", a => a.Type<IntType>())
            .Argument("maxChars", a => a.Type<IntType>())
            .Argument("workspacePath", a => a.Type<StringType>())
            .Type<ObjectType<EngineEnvelopeNode>>()
            .Resolve(async ctx =>
            {
                var parent = ctx.Parent<KnowledgeReadQuery>();
                return await parent.RouteContext(
                    ctx.ArgumentValue<string>("query"),
                    ctx.ArgumentValue<string?>("activeScope"),
                    ctx.ArgumentValue<int?>("maxSections"),
                    ctx.ArgumentValue<int?>("maxChars"),
                    ctx.ArgumentValue<string?>("workspacePath"),
                    ctx.RequestAborted).ConfigureAwait(false);
            });
    }
}
