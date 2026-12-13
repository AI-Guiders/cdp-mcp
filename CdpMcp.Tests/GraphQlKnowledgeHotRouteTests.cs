#nullable enable
using System.Text;
using System.Text.Json;
using AgentNotes.Core;
using Cdp.Core;
using Cdp.ScriptableIde;
using CdpMcp.GraphQl;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using IoPath = System.IO.Path;

namespace CdpMcp.Tests;

public sealed class GraphQlKnowledgeHotRouteTests
{
    [Fact]
    public async Task HotContext_dispatches_memory_session_with_session_workspace()
    {
        string? tool = null;
        IReadOnlyDictionary<string, JsonElement>? captured = null;
        var call = new CdpGraphQlCall
        {
            Session = new SessionContext { ProjectRoot = "D:/ws/open", ScmRoot = "D:/ws/repo" },
            DocStore = new DocumentBufferStore(),
            Settings = new CdpSettings(),
            DispatchToolAsync = (name, args, _) =>
            {
                tool = name;
                captured = args;
                return Task.FromResult("""{"active_scope":"door-to-singularity","loaded_sections":[],"content":""}""");
            }
        };

        var q = new KnowledgeReadQuery(call);
        var node = await q.HotContext();

        Assert.Equal("memory_session_read_hot_context", tool);
        Assert.NotNull(captured);
        Assert.Equal("D:/ws/open", captured!["workspace_path"].GetString());
        Assert.Equal("knowledge_hot_context/v0", node.Schema);
        Assert.True(node.Ok);
    }

    [Fact]
    public async Task RouteContext_dispatches_with_query_and_clamps_limits()
    {
        string? tool = null;
        IReadOnlyDictionary<string, JsonElement>? captured = null;
        var call = new CdpGraphQlCall
        {
            Session = new SessionContext { ProjectRoot = "D:/ws" },
            DocStore = new DocumentBufferStore(),
            Settings = new CdpSettings(),
            DispatchToolAsync = (name, args, _) =>
            {
                tool = name;
                captured = args;
                return Task.FromResult("""{"sections":[],"content":""}""");
            }
        };

        var q = new KnowledgeReadQuery(call);
        _ = await q.RouteContext("index-knowledge-router", maxSections: 99, maxChars: 999);

        Assert.Equal("memory_session_route_context", tool);
        Assert.Equal("index-knowledge-router", captured!["query"].GetString());
        Assert.Equal(20, captured["max_sections"].GetInt32());
        Assert.Equal(1000, captured["max_chars"].GetInt32());
    }

    [Fact]
    public async Task Concepts_executes_graphql_boolean_where_against_okf_graph_and_returns_typed_nodes()
    {
        var tempRoot = IoPath.Combine(IoPath.GetTempPath(), "CdpMcpGraphQlOkfTests", Guid.NewGuid().ToString("N"));
        var knowledge = IoPath.Combine(tempRoot, "knowledge");
        Directory.CreateDirectory(IoPath.Combine(knowledge, "projects", "active-proj"));
        Directory.CreateDirectory(IoPath.Combine(knowledge, "projects", "archived-proj"));
        Directory.CreateDirectory(IoPath.Combine(knowledge, "adr"));

        try
        {
            File.WriteAllText(
                IoPath.Combine(knowledge, "index.md"),
                "---\nokf_version: \"0.3\"\ntitle: GraphQL Test Atlas\n---\n",
                Encoding.UTF8);
            File.WriteAllText(
                IoPath.Combine(knowledge, "projects", "active-proj", "README.md"),
                "---\ntype: Project\ntitle: Active Proj\nstatus: stable\nstate: active\npriority: 2\narchived: false\ntags: [graph, active]\nproject: active-proj\n---\n",
                Encoding.UTF8);
            File.WriteAllText(
                IoPath.Combine(knowledge, "projects", "archived-proj", "README.md"),
                "---\ntype: Project\ntitle: Archived Proj\nstatus: stable\nstate: archived\npriority: 1\narchived: true\ntags: [graph, archived]\nproject: archived-proj\n---\n",
                Encoding.UTF8);
            File.WriteAllText(
                IoPath.Combine(knowledge, "adr", "001.md"),
                "---\ntype: ADR\ntitle: GraphQL OKF ADR\nstatus: stable\ntags: [adr, okf]\n---\n\n## Context\n\nSee [Active](../projects/active-proj/README.md).\n",
                Encoding.UTF8);

            var storage = new NotesStorage();
            string? dispatchedTool = null;

            Task<string> Dispatch(string toolName, IReadOnlyDictionary<string, JsonElement> toolArgs, CancellationToken _)
            {
                dispatchedTool = toolName;
                if (toolName.EndsWith("_kb_get", StringComparison.Ordinal))
                {
                    var p = toolArgs.TryGetValue("path", out var pEl) ? pEl.GetString() : null;
                    var id = toolArgs.TryGetValue("id", out var idEl) ? idEl.GetString() : null;
                    var preview = toolArgs.TryGetValue("preview_lines", out var plEl) ? plEl.GetInt32() : 5;
                    return Task.FromResult(storage.GetConcept(tempRoot, p ?? id, mode: "outline", previewLines: preview));
                }

                var subdir = toolArgs.TryGetValue("subdir", out var sEl) ? sEl.GetString() : null;
                var q = toolArgs.TryGetValue("query", out var qEl) ? qEl.GetString() : null;
                var lim = toolArgs.TryGetValue("limit", out var lEl) ? lEl.GetInt32() : 200;
                var incFields = toolArgs.TryGetValue("include_fields", out var fEl) && fEl.GetBoolean();
                JsonElement? whereJson = toolArgs.TryGetValue("where", out var wEl) ? wEl : null;
                return Task.FromResult(storage.ListKnowledgeFiles(
                    tempRoot,
                    subdir,
                    null,
                    query: q,
                    limit: lim,
                    includeFields: incFields,
                    whereJson: whereJson));
            }

            var gql = """
                {
                  knowledge {
                    concepts(
                      facet: "project",
                      where: {
                        or: [
                          {
                            type: { eq: "Project" },
                            fields: [
                              { key: "archived", eq: true },
                              { key: "priority", eq: 1 }
                            ]
                          },
                          { type: { eq: "ADR" }, not: { status: { eq: DEPRECATED } } }
                        ]
                      },
                      first: 10
                    ) {
                      totalCount
                      returned
                      facet
                      nodes {
                        id
                        path
                        type
                        title
                        status
                        trust
                        tags
                        outDegree
                        inDegree
                        priority: field(key: "priority")
                        archived: field(key: "archived")
                        fields { key value valueKind }
                        outgoing(includeFacets: true) { target targetKind kind field }
                        anchor { wire file }
                      }
                    }
                    concept(id: "adr/001", facet: "project") {
                      id
                      path
                      type
                      title
                      status
                      trust
                      tags
                      outDegree
                      inDegree
                      outgoing { target targetKind kind field targetType title anchor { wire } }
                      sections { id title lineCount }
                      anchor { wire file }
                    }
                  }
                }
                """;

            var services = new ServiceCollection();
            services.AddCdpGraphQl();
            await using var sp = services.BuildServiceProvider();
            var executor = await sp.GetRequiredService<IRequestExecutorManager>().GetExecutorAsync();

            var request = OperationRequestBuilder.New()
                .SetDocument(gql)
                .SetGlobalState(CdpGraphQlCall.StateKey, new CdpGraphQlCall
                {
                    Session = new SessionContext(),
                    DocStore = new DocumentBufferStore(),
                    Settings = new CdpSettings(),
                    DispatchToolAsync = Dispatch
                })
                .Build();

            var result = await executor.ExecuteAsync(request);
            var json = result.ToJson();
            if (result is IAsyncDisposable asyncDisp)
                await asyncDisp.DisposeAsync();
            else if (result is IDisposable disp)
                disp.Dispose();

            using var doc = JsonDocument.Parse(json);
            Assert.False(
                doc.RootElement.TryGetProperty("errors", out var errs) && errs.GetArrayLength() > 0,
                json);
            Assert.False(string.IsNullOrWhiteSpace(dispatchedTool));

            var knowledgeEl = doc.RootElement.GetProperty("data").GetProperty("knowledge");
            var concepts = knowledgeEl.GetProperty("concepts");

            Assert.Equal(2, concepts.GetProperty("totalCount").GetInt32());
            Assert.Equal("project", concepts.GetProperty("facet").GetString());

            var nodes = concepts.GetProperty("nodes").EnumerateArray().ToArray();
            Assert.Equal(2, nodes.Length);
            Assert.Equal("adr/001", nodes[0].GetProperty("id").GetString());
            Assert.Equal("STABLE", nodes[0].GetProperty("status").GetString());
            Assert.Equal("UNVERIFIED", nodes[0].GetProperty("trust").GetString());
            Assert.Equal(1, nodes[0].GetProperty("outDegree").GetInt32());
            Assert.Equal("adr/001.md", nodes[0].GetProperty("anchor").GetProperty("file").GetString());
            Assert.Contains(nodes[0].GetProperty("tags").EnumerateArray(), t => t.GetString() == "okf");

            var archivedNode = nodes[1];
            Assert.Equal("projects/archived-proj/README", archivedNode.GetProperty("id").GetString());
            Assert.Equal(1, archivedNode.GetProperty("priority").GetInt64());
            Assert.True(archivedNode.GetProperty("archived").GetBoolean());
            Assert.Contains(
                archivedNode.GetProperty("fields").EnumerateArray(),
                f => f.GetProperty("key").GetString() == "priority"
                    && f.GetProperty("value").ValueKind == JsonValueKind.Number
                    && f.GetProperty("value").GetInt64() == 1
                    && f.GetProperty("valueKind").GetString() == "NUMBER");
            Assert.Contains(
                archivedNode.GetProperty("outgoing").EnumerateArray(),
                e => e.GetProperty("kind").GetString() == "HAS_FACET"
                    && e.GetProperty("field").GetString() == "project"
                    && e.GetProperty("targetKind").GetString() == "FACET");

            var detail = knowledgeEl.GetProperty("concept");
            Assert.Equal("adr/001", detail.GetProperty("id").GetString());
            Assert.Equal("STABLE", detail.GetProperty("status").GetString());
            Assert.Contains(
                detail.GetProperty("outgoing").EnumerateArray(),
                e => e.GetProperty("target").GetString() == "projects/active-proj/README"
                    && e.GetProperty("kind").GetString() == "MARKDOWN_LINK"
                    && e.GetProperty("targetKind").GetString() == "CONCEPT");
            Assert.Contains(
                detail.GetProperty("sections").EnumerateArray(),
                s => s.GetProperty("title").GetString() == "Context");

            // Voyager must inspect INPUT_OBJECT, ENUM, and OBJECT types without type_not_found.
            var inputFrame = JsonSerializer.SerializeToElement(
                GraphQlAgentVoyager.FrameForExecutor(executor, "KnowledgeConceptFilterInput"));
            Assert.True(inputFrame.GetProperty("ok").GetBoolean());
            Assert.Equal("INPUT_OBJECT", inputFrame.GetProperty("kind").GetString());

            var enumFrame = JsonSerializer.SerializeToElement(
                GraphQlAgentVoyager.FrameForExecutor(executor, "BundleEdgeKind"));
            Assert.True(enumFrame.GetProperty("ok").GetBoolean());
            Assert.Equal("ENUM", enumFrame.GetProperty("kind").GetString());

            var objFrame = JsonSerializer.SerializeToElement(
                GraphQlAgentVoyager.FrameForExecutor(executor, "KnowledgeConcept"));
            Assert.True(objFrame.GetProperty("ok").GetBoolean());
            Assert.Equal("OBJECT", objFrame.GetProperty("kind").GetString());
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Concepts_outgoing_auto_enables_fields_and_facet_all_skips_subdir_misses()
    {
        var capturedIncludeFields = new List<bool>();
        var worldGw = new CdpMcp.Backends.MemoryScopeGateway("memory_world", CdpSettings.DefaultWorldRoots);
        var projectGw = new CdpMcp.Backends.MemoryScopeGateway("memory_project", CdpSettings.DefaultProjectRoots);
        var skillGw = new CdpMcp.Backends.MemoryScopeGateway("memory_skill", CdpSettings.DefaultSkillRoots);

        Task<string> Dispatch(string toolName, IReadOnlyDictionary<string, JsonElement> toolArgs, CancellationToken _)
        {
            var gw = toolName.StartsWith("memory_world_", StringComparison.Ordinal) ? worldGw
                : toolName.StartsWith("memory_project_", StringComparison.Ordinal) ? projectGw
                : skillGw;
            var gated = gw.Apply("kb_list", toolArgs);
            capturedIncludeFields.Add(gated.TryGetValue("include_fields", out var inc) && inc.GetBoolean());
            return Task.FromResult("""
                {
                  "total": 1,
                  "returned": 1,
                  "cache": "hit",
                  "files": [
                    {
                      "id": "adr/001",
                      "path": "adr/001.md",
                      "type": "ADR",
                      "title": "ADR 001",
                      "status": "stable",
                      "trust": "Unverified",
                      "tags": ["adr"],
                      "fields": { "state": "active", "owner": "core" },
                      "out_degree": 0,
                      "in_degree": 0
                    }
                  ]
                }
                """);
        }

        var gql = """
            {
              knowledge {
                concepts(facet: "all", subdir: "adr") {
                  totalCount
                  facet
                  nodes {
                    id
                    outgoing(includeFacets: true, kinds: [HAS_FACET]) {
                      target
                      targetKind
                      kind
                      field
                    }
                  }
                }
              }
            }
            """;

        var services = new ServiceCollection();
        services.AddCdpGraphQl();
        await using var sp = services.BuildServiceProvider();
        var executor = await sp.GetRequiredService<IRequestExecutorManager>().GetExecutorAsync();

        var request = OperationRequestBuilder.New()
            .SetDocument(gql)
            .SetGlobalState(CdpGraphQlCall.StateKey, new CdpGraphQlCall
            {
                Session = new SessionContext(),
                DocStore = new DocumentBufferStore(),
                Settings = new CdpSettings(),
                DispatchToolAsync = Dispatch
            })
            .Build();

        var result = await executor.ExecuteAsync(request);
        var json = result.ToJson();
        if (result is IAsyncDisposable asyncDisp)
            await asyncDisp.DisposeAsync();
        else if (result is IDisposable disp)
            disp.Dispose();

        using var doc = JsonDocument.Parse(json);
        Assert.False(
            doc.RootElement.TryGetProperty("errors", out var errs) && errs.GetArrayLength() > 0,
            json);

        Assert.Single(capturedIncludeFields);
        Assert.True(capturedIncludeFields[0]);

        var concepts = doc.RootElement.GetProperty("data").GetProperty("knowledge").GetProperty("concepts");
        Assert.Equal("all", concepts.GetProperty("facet").GetString());
        Assert.Equal(1, concepts.GetProperty("totalCount").GetInt32());

        var outgoing = concepts.GetProperty("nodes")[0].GetProperty("outgoing").EnumerateArray().ToArray();
        Assert.Contains(
            outgoing,
            e => e.GetProperty("field").GetString() == "state"
                && e.GetProperty("target").GetString() == "state:active");
        Assert.Contains(
            outgoing,
            e => e.GetProperty("field").GetString() == "owner"
                && e.GetProperty("target").GetString() == "owner:core");
    }
}
