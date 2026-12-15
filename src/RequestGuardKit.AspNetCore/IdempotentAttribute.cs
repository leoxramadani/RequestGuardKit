namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Marks an MVC controller, action method, or minimal-API endpoint as idempotent.
/// <para>
/// Attaches endpoint metadata read by <see cref="IdempotencyMiddleware"/>.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class IdempotentAttribute : Attribute
{
}
