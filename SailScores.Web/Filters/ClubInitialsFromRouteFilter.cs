using Microsoft.AspNetCore.Mvc.Filters;

namespace SailScores.Web.Filters;

/// <summary>
/// Gives actions the club in the URL as their clubInitials. The club policies check that club,
/// but model binding prefers a posted form value, so without this a request could be allowed for
/// one club and act on another. A route without clubInitials is left alone.
/// </summary>
public sealed class ClubInitialsFromRouteFilter : IActionFilter
{
    public const string ClubInitialsKey = "clubInitials";

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.RouteData.Values.TryGetValue(ClubInitialsKey, out var routeValue)
            && routeValue is string clubInitials
            && context.ActionDescriptor.Parameters.Any(p =>
                p.Name == ClubInitialsKey && p.ParameterType == typeof(string)))
        {
            context.ActionArguments[ClubInitialsKey] = clubInitials;
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
