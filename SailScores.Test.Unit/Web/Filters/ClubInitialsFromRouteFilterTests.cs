using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using SailScores.Web.Authorization;
using SailScores.Web.Controllers;
using SailScores.Web.Filters;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace SailScores.Test.Unit.Web.Filters;

public class ClubInitialsFromRouteFilterTests
{
    private static IDictionary<string, object> Run(string routeValue, string boundValue)
    {
        var route = new RouteData();
        if (routeValue != null)
        {
            route.Values["clubInitials"] = routeValue;
        }
        var context = new ActionExecutingContext(
            new ActionContext(new DefaultHttpContext(), route, new ActionDescriptor
            {
                Parameters = [new ParameterDescriptor { Name = "clubInitials", ParameterType = typeof(string) }]
            }),
            [],
            new Dictionary<string, object> { ["clubInitials"] = boundValue },
            controller: null);
        new ClubInitialsFromRouteFilter().OnActionExecuting(context);
        return context.ActionArguments;
    }

    [Fact]
    public void OnActionExecuting_PostedClubDiffersFromUrl_UsesUrlClub() =>
        Assert.Equal("LHYC", Run("LHYC", "OTHER")["clubInitials"]);

    [Fact]
    public void OnActionExecuting_RouteWithoutClub_KeepsBoundValue() =>
        Assert.Equal("LHYC", Run(null, "LHYC")["clubInitials"]);

    // A policy only covers the club in the URL: an action that doesn't take it can't check that
    // the record it saves is that club's.
    [Fact]
    public void PostActions_WithClubPolicy_TakeClubInitials()
    {
        var policies = new[]
        {
            AuthorizationPolicies.ClubAdmin, AuthorizationPolicies.SeriesScorekeeper, AuthorizationPolicies.RaceScorekeeper
        };
        var missing = typeof(AdminController).Assembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpPostAttribute>().Any())
            .Where(m => m.GetCustomAttributes<AuthorizeAttribute>()
                .Concat(m.DeclaringType.GetCustomAttributes<AuthorizeAttribute>())
                .Any(a => policies.Contains(a.Policy)))
            .Where(m => m.GetParameters().All(p => p.Name != "clubInitials"))
            .Select(m => $"{m.DeclaringType.Name}.{m.Name}");

        Assert.Empty(missing);
    }
}
