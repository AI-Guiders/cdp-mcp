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
                "---\ntype: Project\ntitle: Active Proj\nstatus: stable\nstate: active\nproject: active-proj\n---\n",
                Encoding.UTF8);
            File.WriteAllText(
                IoPath.Combine(knowledge, "projects", "archived-proj", "README.md"),
                "---\ntype: Project\ntitle: Archived Proj\nstatus: stable\nstate: archived\nproject: archived-proj\n---\n",
                Encoding.UTF8);
            File.WriteAllText(
                IoPath.Combine(knowledge, "adr", "001.md"),
                "---\ntype: ADR\ntitle: GraphQL OKF ADR\nstatus: stable\n---\n\nSee [Active](../projects/active-proj/README.md).\n",
                Encoding.UTF8);

            var storage = new NotesStorage();
            string? dispatchedTool = null;

            var gql = """
                {
                  knowledge {
                    concepts(
                      facet: "project",
                      includeFields: true,
                      where: {
                        or: [
                          { type: { eq: "Project" }, field: { key: "state", eq: "archived" } },
                          { type: { eq: "ADR" }, not: { status: { eq: "deprecated" } } }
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
                        outDegree
                        inDegree
                        fields { key value }
                        anchor { wire file }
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
                    DispatchToolAsync = (toolName, toolArgs, _) =>
                    {
                        dispatchedTool = toolName;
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
            Assert.Equal("memory_project_kb_list", dispatchedTool);

            var concepts = doc.RootElement
                .GetProperty("data")
                .GetProperty("knowledge")
                .GetProperty("concepts");

            Assert.Equal(2, concepts.GetProperty("totalCount").GetInt32());
            Assert.Equal("project", concepts.GetProperty("facet").GetString());

            var nodes = concepts.GetProperty("nodes").EnumerateArray().ToArray();
            Assert.Equal(2, nodes.Length);
            Assert.Equal("adr/001", nodes[0].GetProperty("id").GetString());
            Assert.Equal(1, nodes[0].GetProperty("outDegree").GetInt32());
            Assert.Equal("adr/001.md", nodes[0].GetProperty("anchor").GetProperty("file").GetString());

            Assert.Equal("projects/archived-proj/README", nodes[1].GetProperty("id").GetString());
            Assert.Contains(
                nodes[1].GetProperty("fields").EnumerateArray(),
                f => f.GetProperty("key").GetString() == "state" && f.GetProperty("value").GetString() == "archived");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
