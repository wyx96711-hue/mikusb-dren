using System.Text.Encodings.Web;
using System.Text.Json;

namespace MikuSB.GameServer.Server.CallGS;

public static class CallGSJson
{
    /// <summary>
    /// The client's Lua JSON decoder predates the escaped Unicode form: the default JavaScriptEncoder
    /// writes every non-ASCII character (and '+', '<', '>', '&') as \uXXXX, which the client turns into
    /// a nil function call and silently drops the whole payload. Chinese text is in almost every
    /// response, so this encoder is required, not cosmetic.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
