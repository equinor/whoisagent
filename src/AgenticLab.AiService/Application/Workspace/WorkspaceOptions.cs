namespace AgenticLab.AiService.Application.Workspace;

/// <summary>
/// Whether this deployment offers workspace features: the Ask, Plan and Coder agents, workspace-defined
/// agents and the routes that read caller-supplied server paths. Disable them wherever callers must not
/// reach the server's files, terminal or environment; enabled keeps trusted local use unchanged.
/// </summary>
/// <param name="Enabled">Whether workspace features are offered.</param>
public sealed record WorkspaceOptions(bool Enabled)
{
    /// <summary>Reads <c>Workspace:Enabled</c>, enabled unless explicitly set to <c>false</c>.</summary>
    public static WorkspaceOptions From(IConfiguration configuration) =>
        new(configuration.GetValue("Workspace:Enabled", true));
}
