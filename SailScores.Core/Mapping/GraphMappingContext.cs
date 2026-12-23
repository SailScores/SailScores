using System.Collections.Generic;

namespace SailScores.Core.Mapping;

/// <summary>
/// Remembers the objects already converted during one <c>ToModelGraph()</c> call, so
/// each source object becomes exactly one result object. EF fills in navigations in
/// both directions (Fleet ↔ Competitor, Series ↔ Race, Race ↔ Score), so without this
/// a graph conversion would never finish; with it, back-references point to the parent
/// and shared children (two races' Fleet) stay shared, as AutoMapper left them.
/// Scoring depends on that: it compares <c>score.Race</c> by reference.
/// </summary>
internal sealed class GraphMappingContext
{
    private readonly Dictionary<object, object> _converted = new(ReferenceEqualityComparer.Instance);

    internal bool TryGet<TResult>(object source, out TResult result)
    {
        if (_converted.TryGetValue(source, out var found))
        {
            result = (TResult)found;
            return true;
        }
        result = default;
        return false;
    }

    /// <summary>Call before converting the children, so they can refer back to it.</summary>
    internal void Add(object source, object result) => _converted.Add(source, result);
}
