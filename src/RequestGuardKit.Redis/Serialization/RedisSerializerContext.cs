using System.Text.Json.Serialization;
using RequestGuardKit.Core;

namespace RequestGuardKit.Redis;

/// <summary>
/// Source-generated JSON serializer context for AOT-safe serialization
/// of idempotency models in the Redis provider.
/// </summary>
[JsonSerializable(typeof(IdempotencyRecord))]
[JsonSerializable(typeof(CachedResponse))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(
    WriteIndented = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class RedisSerializerContext : JsonSerializerContext;
