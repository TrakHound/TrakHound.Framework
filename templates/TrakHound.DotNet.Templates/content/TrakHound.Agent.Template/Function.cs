using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TrakHound;
using TrakHound.Agents;
using TrakHound.Agents.Anthropic;
using TrakHound.Functions;

// The input each Run is given. Describe more Parameters (ex. a machine ID) and use them in BuildInput
[FunctionParameter("input", Description = "What to ask the agent to do", Required = true)]
public class Function : TrakHoundFunction
{
    // Configuration Parameters, set in the Function's Configuration on the Instance (and "parameters" in trakhound.debug.json).
    // The Claude parameters (anthropicApiKey, model, effort and refusalFallback) are read by ClaudeAgentModelOptions
    public const string ApisParameter = "apis";
    public const string WritePolicyParameter = "writePolicy";
    public const string MaxTurnsParameter = "maxTurns";
    public const string RouterParameter = "routerId";


    // The Instance creates the Function with this constructor, then sets Client, Volume and Variables
    public Function(ITrakHoundFunctionConfiguration configuration) : base(configuration) { }


    /// <summary>
    /// The model the agent runs on. Claude when it isn't set; tests set it to a ScriptedAgentModel
    /// </summary>
    public IAgentModel Model { get; set; }

    /// <summary>
    /// Where Proposals are kept: the trakhound.agent_proposal Table (reviewed with the TrakHound.Agents.App package) when it isn't set
    /// </summary>
    public IAgentProposalStore Proposals { get; set; }


    protected override async Task<TrakHoundFunctionResponse> OnRun(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        var model = Model;
        if (model == null)
        {
            var apiKey = Configuration.GetParameter(ClaudeAgentModelOptions.ApiKeyParameter);
            if (string.IsNullOrWhiteSpace(apiKey)) return InternalError($"Set the '{ClaudeAgentModelOptions.ApiKeyParameter}' parameter to a Claude API key");

            model = new ClaudeAgentModel(apiKey, ClaudeAgentModelOptions.FromParameters(Configuration.GetParameter));
        }

        AgentToolSet tools;
        try
        {
            tools = await CreateTools(cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return InternalError(ex.Message); // ex. an Api in "apis" isn't loaded
        }

        var runner = new AgentRunner(model, tools, new AgentRunnerOptions
        {
            Limits = new AgentLimits { MaxTurns = GetInt(MaxTurnsParameter, 10) },
            WritePolicy = Enum.TryParse<AgentWritePolicy>(Configuration.GetParameter(WritePolicyParameter), true, out var policy) ? policy : AgentWritePolicy.Propose,
            Proposals = Proposals ?? new TableAgentProposalStore(Client, InstanceId, GetRouterId())
        });

        runner.ToolCalled += (sender, call) => Log(TrakHoundLogLevel.Information, $"Tool {call.Name} ({call.Access}) : {call.Status}");

        var result = await runner.Run(new AgentRunRequest
        {
            AgentId = Configuration.FunctionId,
            RunId = RunId,
            SystemPrompt = ReadPrompt(),
            Input = BuildInput(parameters)
        }, cancellationToken);

        Log(result.Success ? TrakHoundLogLevel.Information : TrakHoundLogLevel.Warning, $"Agent stopped : {result.StopReason} ({result.Turns} turns, {result.Proposals.Count} Proposals)");

        // The summary, stop reason, Proposal IDs and token counts as Response Parameters (200 when it Completed, else 500)
        return result.ToFunctionResponse();
    }


    /// <summary>
    /// The tools the model can call. Read tools run; Write and Destructive ones follow the writePolicy parameter
    /// </summary>
    private async Task<AgentToolSet> CreateTools(CancellationToken cancellationToken)
    {
        // Time Series, Tables, Logs and Functions, read only. Remove the sets the agent doesn't need: fewer tools, better choices
        var tools = AgentTools.All(Client, GetRouterId());

        // The MCP Tools of each Api in the "apis" parameter (ex. "orders,maintenance"). The Api's MCP settings decide which endpoints
        foreach (var apiId in (Configuration.GetParameter(ApisParameter) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            tools.Add(await AgentToolSet.FromApi(Client, apiId, cancellationToken: cancellationToken));
        }

        // Add your own tools here (see the TrakHound.Agents README)

        return tools;
    }

    /// <summary>
    /// The task for this Run, from the input Parameters
    /// </summary>
    private static string BuildInput(IReadOnlyDictionary<string, string> parameters)
    {
        return parameters["input"];
    }

    /// <summary>
    /// The system prompt: prompt.md, built into the assembly
    /// </summary>
    private static string ReadPrompt()
    {
        using var stream = typeof(Function).Assembly.GetManifestResourceStream("prompt.md");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private int GetInt(string name, int defaultValue)
    {
        return int.TryParse(Configuration.GetParameter(name), out var value) && value > 0 ? value : defaultValue;
    }

    private string GetRouterId()
    {
        var value = Configuration.GetParameter(RouterParameter);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
