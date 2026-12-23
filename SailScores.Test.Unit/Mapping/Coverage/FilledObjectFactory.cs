using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace SailScores.Test.Unit.Mapping.Coverage;

/// <summary>
/// Builds objects for mapping tests, with every settable property set to a distinct,
/// non-default value, so a property a conversion forgets shows up as one left empty.
/// Collections get one element. A type already on the current path is not built again
/// (its property is left null, or its collection empty), so cyclic models such as
/// Fleet ↔ Competitor become trees.
/// </summary>
public sealed class FilledObjectFactory
{
    private static readonly DateTime BaseDate = new(2024, 3, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly bool _nullCollections;
    private readonly int _maxDepth;
    private int _counter;

    private FilledObjectFactory(bool nullCollections, int maxDepth)
    {
        _nullCollections = nullCollections;
        _maxDepth = maxDepth;
    }

    /// <summary>
    /// Every property filled; each collection holds one filled element. Asked for a
    /// collection, gives one filled element in it.
    /// </summary>
    public static T Create<T>(int maxDepth = 3) => (T)Create(typeof(T), maxDepth);

    public static object Create(Type type, int maxDepth = 3)
        => new FilledObjectFactory(false, maxDepth).BuildRoot(type);

    /// <summary>
    /// Every property filled, but every collection left null, the way EF leaves a
    /// navigation that wasn't loaded. Asked for a collection, gives one such element in it.
    /// </summary>
    public static T CreateWithNullCollections<T>(int maxDepth = 3)
        => (T)new FilledObjectFactory(true, maxDepth).BuildRoot(typeof(T));

    private object BuildRoot(Type type)
    {
        var elementType = GetCollectionElementType(type);
        return elementType == null
            ? Build(type, new HashSet<Type>(), 0)
            : BuildCollection(type, elementType, new HashSet<Type>(), 0);
    }

    private object Build(Type type, HashSet<Type> path, int depth)
    {
        if (TryCreateSimple(type, out var simple))
        {
            return simple;
        }

        if (type.IsAbstract || type.IsInterface || path.Contains(type) || depth > _maxDepth)
        {
            return null;
        }

        var instance = CreateInstance(type);
        if (instance == null)
        {
            return null;
        }

        if (IsKeyValuePair(type))
        {
            return BuildKeyValuePair(type, path, depth);
        }

        path.Add(type);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            FillProperty(instance, property, path, depth);
        }
        path.Remove(type);

        return instance;
    }

    private void FillProperty(object instance, PropertyInfo property, HashSet<Type> path, int depth)
    {
        var propertyType = property.PropertyType;
        var canSet = property.SetMethod?.IsPublic == true;
        var elementType = GetCollectionElementType(propertyType);

        if (elementType != null)
        {
            if (canSet)
            {
                property.SetValue(instance, _nullCollections ? null : BuildCollection(propertyType, elementType, path, depth));
            }
            else if (!_nullCollections && property.GetValue(instance) is IList existing && !existing.IsReadOnly)
            {
                AddElement(existing, elementType, path, depth);
            }
            return;
        }

        if (canSet)
        {
            property.SetValue(instance, Build(propertyType, path, depth + 1));
        }
    }

    private object BuildCollection(Type collectionType, Type elementType, HashSet<Type> path, int depth)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType));
        AddElement(list, elementType, path, depth);

        if (collectionType.IsArray)
        {
            var array = Array.CreateInstance(elementType, list.Count);
            list.CopyTo(array, 0);
            return array;
        }

        if (collectionType.IsAssignableFrom(list.GetType()))
        {
            return list;
        }

        // A concrete collection type such as HashSet<T> or Collection<T>.
        var concrete = CreateInstance(collectionType);
        var add = collectionType.GetMethod("Add", new[] { elementType });
        if (concrete == null || add == null)
        {
            return null;
        }
        foreach (var item in list)
        {
            add.Invoke(concrete, new[] { item });
        }
        return concrete;
    }

    private void AddElement(IList list, Type elementType, HashSet<Type> path, int depth)
    {
        var element = Build(elementType, path, depth + 1);
        if (element != null)
        {
            list.Add(element);
        }
    }

    private object BuildKeyValuePair(Type type, HashSet<Type> path, int depth)
    {
        var args = type.GetGenericArguments();
        var key = Build(args[0], path, depth + 1);
        var value = Build(args[1], path, depth + 1);
        return Activator.CreateInstance(type, key, value);
    }

    private bool TryCreateSimple(Type type, out object value)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        var n = ++_counter;

        if (underlying.IsEnum)
        {
            var values = Enum.GetValues(underlying);
            value = values.Length == 0 ? Activator.CreateInstance(underlying) : values.GetValue(values.Length - 1);
            return true;
        }

        value = underlying switch
        {
            _ when underlying == typeof(string) => $"text-{n}",
            _ when underlying == typeof(Guid) => new Guid(n, 0, 0, new byte[8]),
            _ when underlying == typeof(bool) => true,
            _ when underlying == typeof(byte) => (byte)(n % 250 + 1),
            _ when underlying == typeof(short) => (short)(n % 30000 + 1),
            _ when underlying == typeof(int) => n,
            _ when underlying == typeof(long) => (long)n,
            _ when underlying == typeof(decimal) => n + 0.25m,
            _ when underlying == typeof(double) => n + 0.5d,
            _ when underlying == typeof(float) => n + 0.5f,
            _ when underlying == typeof(DateTime) => BaseDate.AddDays(n),
            _ when underlying == typeof(DateTimeOffset) => new DateTimeOffset(BaseDate.AddDays(n)),
            _ when underlying == typeof(DateOnly) => DateOnly.FromDateTime(BaseDate.AddDays(n)),
            _ when underlying == typeof(TimeOnly) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(n % 1440)),
            _ when underlying == typeof(TimeSpan) => TimeSpan.FromMinutes(n),
            _ when underlying == typeof(byte[]) => new byte[] { (byte)n, 1, 2 },
            _ => null
        };

        if (value == null)
        {
            _counter--;
            return false;
        }
        return true;
    }

    internal static Type GetCollectionElementType(Type type)
    {
        if (type == typeof(string) || type == typeof(byte[]))
        {
            return null;
        }
        if (type.IsArray)
        {
            return type.GetElementType();
        }
        if (!typeof(IEnumerable).IsAssignableFrom(type) || IsDictionary(type))
        {
            return null;
        }

        var enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? type
            : type.GetInterfaces().FirstOrDefault(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return enumerable?.GetGenericArguments()[0];
    }

    private static bool IsDictionary(Type type)
        => typeof(IDictionary).IsAssignableFrom(type)
           || type.GetInterfaces().Append(type).Any(i =>
               i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>));

    private static bool IsKeyValuePair(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);

    private static object CreateInstance(Type type)
    {
        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }
        var constructor = type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        return constructor?.Invoke(null);
    }
}
