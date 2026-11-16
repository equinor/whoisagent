using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AgenticLab.AiService.Application.Workspace;
using AgenticLab.AiService.Endpoints;
using AgenticLab.AiService.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AgenticLab.AiService.Tests;

/// <summary>Disabling workspace features removes every agent and route that reads caller-supplied server paths.</summary>
public sealed class WorkspaceSwitchTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agentic-lab-switch-").FullName;

    public WorkspaceSwitchTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "agents"));
        File.WriteAllText(Path.Combine(_root, "agents", "reviewer.agent.yaml"),
            "name: Reviewer\ndescription: Reviews code.\ntools: [ReadFile]\npersona: Be thorough.\n");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void Options_AreEnabledUnlessExplicitlyDisabled(string? value, bool expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Workspace:Enabled"] = value }).Build();
        Assert.Equal(expected, WorkspaceOptions.From(configuration).Enabled);
    }

    [Fact]
    public async Task Disabled_RemovesWorkspaceAgentsRoutesAndChatFallback()
    {
        await using var app = await StartAsync(enabled: false);
        using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        var agents = await AgentNamesAsync(client);
        Assert.Contains(SharedAgentNames.Chat, agents);
        Assert.All(new[] { SharedAgentNames.Ask, SharedAgentNames.Plan, SharedAgentNames.Coder },
            name => Assert.DoesNotContain(name, agents));

        foreach (var route in new[] { "/skills", "/instructions", "/agents/workspace" })
        {
            using var response = await client.PostAsJsonAsync(route, new { Workspace = _root });
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        using (var browse = await client.PostAsJsonAsync("/workspaces", new { Bases = new[] { _root } }))
        {
            Assert.Equal(HttpStatusCode.NotFound, browse.StatusCode);
        }

        // Reviewer exists in the workspace, so only the switch keeps /chat from loading its file.
        foreach (var agent in new[] { SharedAgentNames.Coder, "Reviewer" })
        {
            using var chat = await client.PostAsJsonAsync("/chat", new { Message = "hi", Agent = agent, Workspace = _root });
            Assert.Equal(HttpStatusCode.BadRequest, chat.StatusCode);
            Assert.StartsWith($"Unknown agent '{agent}'", await chat.Content.ReadFromJsonAsync<string>());
        }

        using var stream = await client.PostAsJsonAsync("/chat/stream",
            new { Message = "hi", Agent = "Reviewer", SessionId = "switch-test", ConversationId = "switch-test", Workspace = _root });
        var first = FirstEvent(await stream.Content.ReadAsStringAsync());
        Assert.Equal("error", first.Kind);
        Assert.Equal("Unknown agent 'Reviewer'", first.Label);
    }

    [Fact]
    public async Task Enabled_KeepsWorkspaceAgentsAndRoutes()
    {
        await using var app = await StartAsync(enabled: true);
        using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        Assert.Contains(SharedAgentNames.Coder, await AgentNamesAsync(client));
        using var skills = await client.PostAsJsonAsync("/skills", new { Workspace = _root });
        Assert.Equal(HttpStatusCode.OK, skills.StatusCode);
        using var listed = await client.PostAsJsonAsync("/agents/workspace", new { Workspace = _root });
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Contains("Reviewer", await listed.Content.ReadAsStringAsync());
    }

    private static async Task<WebApplication> StartAsync(bool enabled)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Models:Provider"] = "AzureOpenAI",
            ["AzureOpenAI:Endpoint"] = "https://unused.invalid", ["AzureOpenAI:Deployment"] = "test",
            ["AzureOpenAI:ApiKey"] = "not-used-by-this-test",
        });
        var workspace = new WorkspaceOptions(enabled);
        builder.Services.AddHarnessTools().AddWorkspaceFeatures(workspace).AddVendorHarnesses().AddDemoAgents(workspace)
            .AddConversationMemory(builder.Configuration).AddFlowTracing().AddDiscovery();
        var app = builder.Build();
        app.MapAgentEndpoints();
        app.MapWorkspaceEndpoints();
        app.MapChatEndpoints();
        await app.StartAsync();
        return app;
    }

    private static async Task<string[]> AgentNamesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<AgentList>("/agents"))!.Agents.Select(agent => agent.Name).ToArray();

    private static StreamEvent FirstEvent(string stream) => JsonSerializer.Deserialize<StreamEvent>(
        stream.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..],
        JsonSerializerOptions.Web)!;

    private sealed record AgentList(IReadOnlyList<AgentEntry> Agents);
    private sealed record AgentEntry(string Name);
    private sealed record StreamEvent(string Kind, string Label);
}
