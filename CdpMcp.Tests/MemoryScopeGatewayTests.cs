#nullable enable
using System.Text.Json;
using CdpMcp.Backends;
using Xunit;

namespace CdpMcp.Tests;

public sealed class MemoryScopeGatewayTests
{
    [Fact]
    public void Kb_get_file_path_alias_maps_to_path()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "kb_get",
            new Dictionary<string, JsonElement>
            {
                ["file_path"] = JsonSerializer.SerializeToElement("META/environment-axioms.md")
            });
        Assert.Equal("META/environment-axioms.md", args["path"].GetString());
        Assert.False(args.ContainsKey("file_path"));
    }

    [Fact]
    public void World_dot_root_allows_knowledge_hub_file()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "kb_get",
            new Dictionary<string, JsonElement>
            {
                ["path"] = JsonSerializer.SerializeToElement("SHOWCASE.md")
            });
        Assert.Equal("SHOWCASE.md", args["path"].GetString());
    }

    [Fact]
    public void World_dot_root_refuses_non_hub_subdir()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var ex = Assert.Throws<ArgumentException>(() => gw.Apply(
            "kb_get",
            new Dictionary<string, JsonElement>
            {
                ["path"] = JsonSerializer.SerializeToElement("work/projects/x.md")
            }));
        Assert.Contains("outside memory_world roots", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Project_without_dot_still_refuses_hub_file()
    {
        var gw = new MemoryScopeGateway("memory_project", ["work/projects", "personal"]);
        var ex = Assert.Throws<ArgumentException>(() => gw.Apply(
            "kb_get",
            new Dictionary<string, JsonElement>
            {
                ["path"] = JsonSerializer.SerializeToElement("SHOWCASE.md")
            }));
        Assert.Contains("knowledge-root hub files need", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void List_without_subdir_injects_allowed_roots_without_forcing_worlds()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "kb_list",
            new Dictionary<string, JsonElement>());
        Assert.False(args.ContainsKey("subdir"));
        Assert.True(args.TryGetValue("allowed_roots", out var rootsEl));
        var roots = rootsEl.EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["worlds", "META", "."], roots);
    }

    [Fact]
    public void List_path_dot_maps_to_subdir_hub_no_worlds_inject()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "kb_list",
            new Dictionary<string, JsonElement>
            {
                ["path"] = JsonSerializer.SerializeToElement(".")
            });
        Assert.Equal(".", args["subdir"].GetString());
        Assert.Equal(".", args["path"].GetString());
    }

    [Fact]
    public void List_subdir_dot_keeps_hub_no_worlds_inject()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "kb_list",
            new Dictionary<string, JsonElement>
            {
                ["subdir"] = JsonSerializer.SerializeToElement(".")
            });
        Assert.Equal(".", args["subdir"].GetString());
    }

    [Fact]
    public void Kb_add_dir_and_kb_update_move_to_enforce_roots()
    {
        var gw = new MemoryScopeGateway("memory_project", ["work/projects", "personal"]);
        var addArgs = gw.Apply("kb_add", new Dictionary<string, JsonElement>
        {
            ["dir"] = JsonSerializer.SerializeToElement("work/projects/foo")
        });
        Assert.Equal("work/projects/foo", addArgs["dir"].GetString());

        Assert.Throws<ArgumentException>(() => gw.Apply("kb_update", new Dictionary<string, JsonElement>
        {
            ["path"] = JsonSerializer.SerializeToElement("work/projects/foo/README.md"),
            ["move_to"] = JsonSerializer.SerializeToElement("worlds/outside/README.md")
        }));
    }

    [Fact]
    public void Knowledge_tags_without_subdir_stays_federated()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "knowledge_tags",
            new Dictionary<string, JsonElement>
            {
                ["query"] = JsonSerializer.SerializeToElement("ai-incidents")
            });
        Assert.False(args.ContainsKey("subdir"));
    }

    [Fact]
    public void Knowledge_tags_explicit_subdir_validates()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "knowledge_tags",
            new Dictionary<string, JsonElement>
            {
                ["subdir"] = JsonSerializer.SerializeToElement("worlds")
            });
        Assert.Equal("worlds", args["subdir"].GetString());
    }

    [Fact]
    public void Recall_knowledge_without_subdir_stays_federated()
    {
        var gw = new MemoryScopeGateway("memory_world", ["worlds", "META", "."]);
        var args = gw.Apply(
            "recall_knowledge",
            new Dictionary<string, JsonElement>
            {
                ["query"] = JsonSerializer.SerializeToElement("ai-incidents")
            });
        Assert.False(args.ContainsKey("subdir"));
    }
}
