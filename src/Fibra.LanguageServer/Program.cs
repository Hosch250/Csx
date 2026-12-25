using System.Text.Json;
using System.Text.Json.Serialization;
using Fibra.LanguageServer;
using StreamJsonRpc;

// Speaks the Language Server Protocol over stdin and stdout.
var formatter = new SystemTextJsonFormatter
{
    JsonSerializerOptions = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull },
};
using var output = Console.OpenStandardOutput();
using var input = Console.OpenStandardInput();
// Anything that a library prints would break the protocol.
Console.SetOut(Console.Error);

using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(output, input, formatter));
rpc.AddLocalRpcTarget(new Server(rpc));
rpc.StartListening();
await rpc.Completion;
// The editor is gone. Loading projects may have left threads that would keep the process alive.
Environment.Exit(0);
