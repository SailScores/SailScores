using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using SailScores.Web.Controllers;
using SailScores.Web.Framing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace SailScores.Test.Unit.Web.Framing;

/// <summary>
/// Guards which pages other websites may frame. Opening up a page is a deliberate change:
/// update <see cref="ExpectedFramableActions"/> when you add [AllowFraming].
/// </summary>
public class AllowFramingCoverageTests
{
    private static readonly string[] ExpectedFramableActions =
    {
        "Club.Index",
        "Competitor.Details",
        "Competitor.Index",
        "Error.Error",
        "Race.Details",
        "Race.Index",
        "RaceSet.Board",
        "RaceSet.Details",
        "Regatta.Details",
        "Regatta.Index",
        "Series.Details",
        "Series.Index",
    };

    // Data any site may read, because pages in a sandboxed iframe load it. Public data only.
    private static readonly string[] ExpectedEmbedDataActions =
    {
        "Competitor.Chart",
        "Competitor.HandicapChart",
        "Competitor.WindStats",
        "RaceSet.BoardContent",
        "Series.Chart",
    };

    [Fact]
    public void EmbedDataActions_MatchTheReviewedList()
    {
        var actual = Actions()
            .Where(m => m.GetCustomAttribute<EnableCorsAttribute>()?.PolicyName == EmbedMode.DataCorsPolicy)
            .Select(Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedEmbedDataActions, actual);
    }

    [Fact]
    public void FramableActions_MatchTheReviewedList()
    {
        var actual = FramableActions()
            .Select(Name)
            .Distinct()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedFramableActions, actual);
    }

    [Fact]
    public void FramableActions_AreNotPostsOrPolicyProtected()
    {
        var problems = new List<string>();
        foreach (var action in FramableActions())
        {
            var controller = action.DeclaringType!;
            if (action.GetCustomAttributes<HttpMethodAttribute>()
                .Any(a => a.HttpMethods.Any(m => m != "GET")))
            {
                problems.Add($"{Name(action)} accepts a non-GET method");
            }

            var actionPolicy = action.GetCustomAttributes<AuthorizeAttribute>()
                .Any(a => a.Policy != null);
            var controllerPolicy = controller.GetCustomAttributes<AuthorizeAttribute>()
                .Any(a => a.Policy != null)
                && action.GetCustomAttribute<AllowAnonymousAttribute>() == null;
            if (actionPolicy || controllerPolicy)
            {
                problems.Add($"{Name(action)} requires an authorization policy");
            }
        }

        Assert.Empty(problems);
    }

    // Otherwise the embedded page could be served to someone visiting SailScores, or the reverse.
    [Fact]
    public void FramableActions_WithResponseCaching_CacheEmbedModeSeparately()
    {
        var problems = FramableActions()
            .Where(a => a.GetCustomAttribute<ResponseCacheAttribute>() is { NoStore: false } cache
                        && cache.VaryByQueryKeys?.Contains(EmbedMode.QueryKey) != true)
            .Select(Name);

        Assert.Empty(problems);
    }

    // Otherwise a visitor could be served the list of another season or fleet.
    [Fact]
    public void SeriesIndex_Cache_VariesByEveryFilter()
    {
        var index = typeof(SeriesController).GetMethod(nameof(SeriesController.Index))!;
        var filters = index.GetParameters().Select(p => p.Name).Where(n => n != "clubInitials");

        Assert.Empty(filters.Except(index.GetCustomAttribute<ResponseCacheAttribute>()!.VaryByQueryKeys!));
    }

    private static IEnumerable<MethodInfo> FramableActions() => Actions()
        .Where(m => m.GetCustomAttribute<AllowFramingAttribute>() != null
                    || m.DeclaringType!.GetCustomAttribute<AllowFramingAttribute>() != null);

    private static IEnumerable<MethodInfo> Actions() =>
        typeof(SeriesController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && m.GetCustomAttribute<NonActionAttribute>() == null));

    private static string Name(MethodInfo action) =>
        $"{action.DeclaringType!.Name.Replace("Controller", "")}.{action.Name}";
}
