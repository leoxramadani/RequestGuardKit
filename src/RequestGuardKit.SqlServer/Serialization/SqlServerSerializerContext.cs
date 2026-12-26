using System.Text.Json.Serialization;
using RequestGuardKit.Core;

namespace RequestGuardKit.SqlServer;

[JsonSerializable(typeof(CachedResponse))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(
    WriteIndented = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class SqlServerSerializerContext : JsonSerializerContext;
