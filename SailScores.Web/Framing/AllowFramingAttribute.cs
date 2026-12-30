namespace SailScores.Web.Framing;

/// <summary>
/// Lets other websites show this action's page in an iframe. Every other page can only be
/// framed by SailScores itself (see <see cref="FramingPolicyMiddleware"/>). Use it only on
/// public, read-only pages: never on admin, scorekeeper, sign-in or POST actions.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
public sealed class AllowFramingAttribute : Attribute
{
}
