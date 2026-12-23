using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Mapping;

public static class MappingHelpers
{
    /// <summary>
    /// Maps each item. A null source gives an empty list, as AutoMapper did:
    /// EF leaves navigations that weren't loaded null, and callers expect a list.
    /// </summary>
    public static List<TDestination> MapList<TSource, TDestination>(
        this IEnumerable<TSource> source,
        Func<TSource, TDestination> map)
        => source?.Select(map).ToList() ?? new List<TDestination>();
}
