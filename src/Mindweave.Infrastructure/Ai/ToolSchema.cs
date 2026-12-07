using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Ai;

/// <summary>A tool's input schema as every protocol sends it: a JSON object, an empty one when the tool takes nothing.</summary>
internal static class ToolSchema
{
    internal static JsonNode Of(ChatTool tool)
    {
        if (string.IsNullOrWhiteSpace(tool.ParametersSchema))
        {
            return new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
        }

        try
        {
            return JsonNode.Parse(tool.ParametersSchema) as JsonObject
                ?? throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"The input schema of tool {tool.Name} is not a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"The input schema of tool {tool.Name} is not valid JSON.", ex);
        }
    }
}
