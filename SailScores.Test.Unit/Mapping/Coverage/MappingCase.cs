using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace SailScores.Test.Unit.Mapping.Coverage;

/// <summary>
/// One conversion for <see cref="MappingCoverageTests"/>: how to run it on a filled
/// source, and which target properties it leaves empty on purpose.
/// </summary>
public sealed class MappingCase
{
    private readonly Func<object> _createFilled;
    private readonly Func<object> _createWithNullCollections;
    private readonly Func<object, object> _convert;

    private MappingCase(
        string name,
        string method,
        Type sourceType,
        Type targetType,
        Func<object> createFilled,
        Func<object> createWithNullCollections,
        Func<object, object> convert,
        string[] leftEmpty)
    {
        Name = name;
        Method = method;
        SourceType = sourceType;
        TargetType = targetType;
        _createFilled = createFilled;
        _createWithNullCollections = createWithNullCollections;
        _convert = convert;
        LeftEmpty = leftEmpty;
    }

    public string Name { get; }
    public string Method { get; }
    public Type SourceType { get; }
    public Type TargetType { get; }

    /// <summary>Target properties the conversion leaves empty on purpose.</summary>
    public string[] LeftEmpty { get; }

    /// <summary>A conversion that returns a new object.</summary>
    public static MappingCase Of<TSource, TTarget>(
        string method,
        Func<TSource, TTarget> convert,
        params string[] leftEmpty)
        => new(
            $"{ShortName(typeof(TSource))}.{method} → {ShortName(typeof(TTarget))}",
            method,
            typeof(TSource),
            typeof(TTarget),
            () => FilledObjectFactory.Create<TSource>(),
            () => FilledObjectFactory.CreateWithNullCollections<TSource>(),
            s => convert((TSource)s),
            leftEmpty);

    /// <summary>A conversion that copies onto a new, empty target.</summary>
    public static MappingCase Copy<TSource, TTarget>(
        Action<TSource, TTarget> copy,
        params string[] leftEmpty)
        where TTarget : new()
        => new(
            $"{ShortName(typeof(TSource))}.CopyTo({ShortName(typeof(TTarget))})",
            "CopyTo",
            typeof(TSource),
            typeof(TTarget),
            () => FilledObjectFactory.Create<TSource>(),
            () => FilledObjectFactory.CreateWithNullCollections<TSource>(),
            s =>
            {
                var target = new TTarget();
                copy((TSource)s, target);
                return target;
            },
            leftEmpty);

    public object ConvertFilled() => _convert(_createFilled());

    public object ConvertWithNullCollections() => _convert(_createWithNullCollections());

    public override string ToString() => Name;

    /// <summary>
    /// The target's settable properties that are empty: null, the type's default value,
    /// an empty string or an empty collection. A list result is checked by its first item.
    /// </summary>
    public static IReadOnlyList<string> FindEmpty(object result)
    {
        if (result is IList list && result.GetType().IsGenericType)
        {
            return list.Count == 0 ? new[] { "[0]" } : FindEmpty(list[0]);
        }

        return result.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0)
            .Where(p => IsEmpty(p.GetValue(result), p.PropertyType))
            .Select(p => p.DeclaringType != result.GetType() && IsHidden(result.GetType(), p)
                ? $"{p.DeclaringType.Name}.{p.Name}"
                : p.Name)
            .Distinct()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsEmpty(object value, Type type)
    {
        switch (value)
        {
            case null:
                return true;
            case string s:
                return s.Length == 0;
            case IEnumerable e:
                return !e.Cast<object>().Any();
        }

        return type.IsValueType && Nullable.GetUnderlyingType(type) == null
            && value.Equals(Activator.CreateInstance(type));
    }

    // A property a derived class hides with `new`: both show up, so name the base one.
    private static bool IsHidden(Type type, PropertyInfo property)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Count(p => p.Name == property.Name) > 1;

    private static string ShortName(Type type)
    {
        if (type.IsGenericType)
        {
            return $"{type.Name.Split('`')[0]}<{string.Join(",", type.GetGenericArguments().Select(ShortName))}>";
        }

        var ns = type.Namespace ?? "";
        var prefix = ns switch
        {
            "SailScores.Database.Entities" => "Db.",
            "SailScores.Core.Model" => "Model.",
            "SailScores.Api.Dtos" => "Dto.",
            _ => ""
        };
        return prefix + type.Name;
    }
}
