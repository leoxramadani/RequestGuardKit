using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Marks an MVC controller, action method, or minimal-API endpoint as idempotent,
/// with optional per-endpoint overrides for <see cref="IdempotencyOptions"/>.
/// <para>
/// Attaches endpoint metadata read by <see cref="IdempotencyMiddleware"/> and <see cref="IdempotencyExecutor"/>.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class IdempotentAttribute : Attribute
{
    private bool _requireKey;
    private FailureBehavior _onStoreFailure;

    /// <summary>
    /// Optional per-endpoint expiration in seconds. When greater than 0, overrides
    /// <see cref="IdempotencyOptions.DefaultExpiration"/>.
    /// </summary>
    public int ExpirationSeconds { get; set; }

    /// <summary>
    /// Optional per-endpoint override for <see cref="IdempotencyOptions.RequireKey"/>.
    /// </summary>
    public bool RequireKey
    {
        get => _requireKey;
        set
        {
            _requireKey = value;
            HasRequireKeyOverride = true;
        }
    }

    /// <summary>
    /// Optional per-endpoint override for <see cref="IdempotencyOptions.OnStoreFailure"/>.
    /// </summary>
    public FailureBehavior OnStoreFailure
    {
        get => _onStoreFailure;
        set
        {
            _onStoreFailure = value;
            HasOnStoreFailureOverride = true;
        }
    }

    internal bool HasRequireKeyOverride { get; private set; }
    internal bool HasOnStoreFailureOverride { get; private set; }
}
