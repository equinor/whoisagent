namespace AgenticLab.Web.Learning;

internal sealed record SharingWay(
    string Id, string Label, string Summary, string Handover, string RunsWhere, string Access,
    string Upkeep, string Everyday, string InTheLab);

internal sealed class SharingStory
{
    internal static IReadOnlyList<LearningNode> UseSteps { get; } = Array.AsReadOnly<LearningNode>(
    [
        new("you", "You", "Ask your own agent, as usual."),
        new("your-agent", "Your agent", "Picks a helper that is good at the task, and asks it."),
        new("other-agent", "Another agent", "Does its part and sends the answer back."),
    ]);

    internal static IReadOnlyList<SharingWay> Ways { get; } = Array.AsReadOnly<SharingWay>(
    [
        new("recipe", "The recipe",
            "A file or template that others copy into their own tool.",
            "The written instructions: a name, a description, what the agent should do and which tools it may use.",
            "In each person's own tool. Every copy runs on its own.",
            "The access of the person using it. A copy can reach only what their tool allows.",
            "Each person looks after their own copy. Copies do not update themselves, so share improvements as a new version.",
            "Sharing a recipe: everyone cooks in their own kitchen, with their own ingredients.",
            "The Reviewer agent in this project is one short file: a name, a description, two read-only tools and its instructions."),
        new("running", "A running agent",
            "Others ask an agent that you keep running.",
            "An address where others can ask it, and a description of what it is good at. Its instructions and tools stay with you.",
            "On your setup. Others send a question and get an answer back.",
            "The access you set up for it. Decide who may ask it, and let it reach only what the task needs.",
            "You do. You keep it available, update it and pay for its use.",
            "Asking an expert colleague: you describe what you need, and they use their own knowledge and tools.",
            "Orchestrator asks Research and Poet, which run in a separate service. Each is just a name, a description and instructions. Turn on A2A agents in live flow to watch."),
        new("tool", "A tool",
            "One capability that many agents can use.",
            "One clearly described action, such as telling the current time, and the input it needs.",
            "Where its owner runs it. Agents call it when they need it.",
            "The access its owner gave it, shared by every agent that calls it. Keep that access narrow.",
            "The tool's owner. One fix helps every agent that uses it.",
            "A shared printer: it does one job, and anyone who is allowed can use it.",
            "TimeKeeper gets the current time from a separate tool server. Turn on MCP servers in live flow to see it."),
    ]);

    internal static IReadOnlyList<LearningNode> LabelRows { get; } = Array.AsReadOnly<LearningNode>(
    [
        new("owner", "Owner", "Reporting team, with a named contact person"),
        new("purpose", "Purpose", "Reviews a report and suggests improvements"),
        new("reach", "Can read or do", "Reads the report you give it. Cannot edit, send or delete anything."),
        new("risk", "Risk level", "Low: read-only, changes nothing"),
        new("guardrails", "Guardrails", "Suggestions only. A person decides what to change."),
        new("users", "Who may use it", "Everyone in the department"),
    ]);

    internal static IReadOnlyList<string> Captions { get; } = Array.AsReadOnly<string>(
    [
        "Use: you ask your agent, it asks another agent, and the answer comes back to you.",
        "Share: there are three common ways. Each one answers the same four questions.",
        "Trust: before you rely on a shared agent, read its label.",
    ]);

    internal SharingWay Way { get; private set; } = Ways[0];
    internal int Beat { get; private set; }
    internal bool CanPrevious => Beat > 0;
    internal bool CanNext => Beat < Captions.Count - 1;
    internal string Caption => Captions[Beat];

    internal void SelectWay(string? id) => Way = Ways.FirstOrDefault(way => way.Id == id) ?? Way;
    internal void Move(int offset) => Beat = (int)Math.Clamp((long)Beat + offset, 0, Captions.Count - 1);
    internal void Complete() => Beat = Captions.Count - 1;
    internal void Restart() => Beat = 0;
}
