#pragma warning disable CS8714

using System.Collections;
using System.Collections.Generic;

// "Func" to tutaj Bcl.Func; dla interpretera to ten sam typ co System.Func.
namespace Bcl.Linq;

public interface IOrderedEnumerable<T> : IEnumerable<T>
{
    /// <summary>Porównanie z dotychczasowych OrderBy i ThenBy.</summary>
    Comparison<T> Order { get; }

    /// <summary>To, co sortujemy.</summary>
    IEnumerable<T> Source { get; }
}

sealed class Ordered<T>(IEnumerable<T> source, Comparison<T> order)
    : IOrderedEnumerable<T>
{
    public Comparison<T> Order => order;
    public IEnumerable<T> Source => source;

    public IEnumerator<T> GetEnumerator()
    {
        T[] items = source.ToArray();
        Collections.Generic.Sorting.Sort(items, items.Length, order);
        foreach (T item in items) yield return item;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public interface IGrouping<K, T> : IEnumerable<T>
{
    K Key { get; }
}

sealed class Group<K, T>(K key) : IGrouping<K, T>
{
    public readonly List<T> Items = [];

    public K Key => key;
    public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public static class Enumerable
{
    static InvalidOperationException Empty => new("Empty collection");

    public static IEnumerable<int> Range(int start, int count)
    {
        for (int i = 0; i < count; i++) yield return start + i;
    }

    public static IEnumerable<T> Repeat<T>(T item, int count)
    {
        for (int i = 0; i < count; i++) yield return item;
    }

    public static IEnumerable<T> Where<T>(
        this IEnumerable<T> source, Func<T, bool> match)
    {
        foreach (T item in source) if (match(item)) yield return item;
    }

    public static IEnumerable<R> Select<T, R>(
        this IEnumerable<T> source, Func<T, R> change)
    {
        foreach (T item in source) yield return change(item);
    }

    public static IEnumerable<R> Select<T, R>(
        this IEnumerable<T> source, Func<T, int, R> change)
    {
        int index = 0;
        foreach (T item in source) yield return change(item, index++);
    }

    public static IEnumerable<R> SelectMany<T, R>(
        this IEnumerable<T> source, Func<T, IEnumerable<R>> change)
    {
        foreach (T item in source)
            foreach (R inner in change(item)) yield return inner;
    }

    public static IEnumerable<T> Concat<T>(
        this IEnumerable<T> source, IEnumerable<T> other)
    {
        foreach (T item in source) yield return item;
        foreach (T item in other) yield return item;
    }

    public static IEnumerable<T> Append<T>(
        this IEnumerable<T> source, T last)
    {
        foreach (T item in source) yield return item;
        yield return last;
    }

    public static IEnumerable<T> Take<T>(this IEnumerable<T> source, int count)
    {
        if (count <= 0) yield break;
        foreach (T item in source)
        {
            yield return item;
            if (--count == 0) yield break;
        }
    }

    public static IEnumerable<T> Skip<T>(this IEnumerable<T> source, int count)
    {
        foreach (T item in source) if (--count < 0) yield return item;
    }

    public static IEnumerable<T> TakeWhile<T>(
        this IEnumerable<T> source, Func<T, bool> match)
    {
        foreach (T item in source)
        {
            if (!match(item)) yield break;
            yield return item;
        }
    }

    public static IEnumerable<T> Distinct<T>(this IEnumerable<T> source)
    {
        var seen = new HashSet<T>();
        foreach (T item in source) if (seen.Add(item)) yield return item;
    }

    public static IEnumerable<T> Reverse<T>(this IEnumerable<T> source)
    {
        T[] items = source.ToArray();
        for (int i = items.Length - 1; i >= 0; i--) yield return items[i];
    }

    public static IEnumerable<T> Reverse<T>(this T[] source) =>
        Reverse((IEnumerable<T>)source);

    public static IEnumerable<R> Zip<A, B, R>(
        this IEnumerable<A> source, IEnumerable<B> other, Func<A, B, R> join)
    {
        using IEnumerator<B> second = other.GetEnumerator();
        foreach (A item in source)
        {
            if (!second.MoveNext()) yield break;
            yield return join(item, second.Current);
        }
    }

    public static IEnumerable<IGrouping<K, T>> GroupBy<T, K>(
        this IEnumerable<T> source, Func<T, K> key)
    {
        var groups = new Dictionary<K, Group<K, T>>();
        foreach (T item in source)
        {
            K of = key(item);
            if (!groups.TryGetValue(of, out Group<K, T>? group))
                groups[of] = group = new(of);
            group.Items.Add(item);
        }
        foreach (Group<K, T> group in groups.Values) yield return group;
    }

    public static IOrderedEnumerable<T> OrderBy<T, K>(
        this IEnumerable<T> source, Func<T, K> key) =>
        new Ordered<T>(source, By(key));

    public static IOrderedEnumerable<T> OrderByDescending<T, K>(
        this IEnumerable<T> source, Func<T, K> key)
    {
        Comparison<T> order = By(key);
        return new Ordered<T>(source, (a, b) => order(b, a));
    }

    public static IOrderedEnumerable<T> ThenBy<T, K>(
        this IOrderedEnumerable<T> source, Func<T, K> key) =>
        Then(source, By(key));

    public static IOrderedEnumerable<T> ThenByDescending<T, K>(
        this IOrderedEnumerable<T> source, Func<T, K> key)
    {
        Comparison<T> order = By(key);
        return Then(source, (a, b) => order(b, a));
    }

    static Comparison<T> By<T, K>(Func<T, K> key) =>
        (a, b) => Comparer<K>.Default.Compare(key(a), key(b));

    static Ordered<T> Then<T>(IOrderedEnumerable<T> source, Comparison<T> next)
    {
        Comparison<T> first = source.Order;
        return new(source.Source, (a, b) =>
        {
            int order = first(a, b);
            return order != 0 ? order : next(a, b);
        });
    }

    public static List<T> ToList<T>(this IEnumerable<T> source) =>
        new(source);

    public static T[] ToArray<T>(this IEnumerable<T> source) =>
        new List<T>(source).ToArray();

    public static HashSet<T> ToHashSet<T>(this IEnumerable<T> source) =>
        new(source);

    public static Dictionary<K, T> ToDictionary<T, K>(
        this IEnumerable<T> source, Func<T, K> key) where K : notnull =>
        ToDictionary(source, key, item => item);

    public static Dictionary<K, V> ToDictionary<T, K, V>(
        this IEnumerable<T> source, Func<T, K> key, Func<T, V> value)
        where K : notnull
    {
        var result = new Dictionary<K, V>();
        foreach (T item in source) result.Add(key(item), value(item));
        return result;
    }

    public static int Count<T>(this IEnumerable<T> source)
    {
        int count = 0;
        foreach (T _ in source) count++;
        return count;
    }

    public static int Count<T>(
        this IEnumerable<T> source, Func<T, bool> match) =>
        source.Where(match).Count();

    public static bool Any<T>(this IEnumerable<T> source)
    {
        foreach (T _ in source) return true;
        return false;
    }

    public static bool Any<T>(
        this IEnumerable<T> source, Func<T, bool> match) =>
        source.Where(match).Any();

    public static bool All<T>(
        this IEnumerable<T> source, Func<T, bool> match)
    {
        foreach (T item in source) if (!match(item)) return false;
        return true;
    }

    public static bool Contains<T>(this IEnumerable<T> source, T wanted)
    {
        foreach (T item in source)
            if (EqualityComparer<T>.Default.Equals(item, wanted)) return true;
        return false;
    }

    public static T First<T>(this IEnumerable<T> source)
    {
        foreach (T item in source) return item;
        throw Empty;
    }

    public static T First<T>(
        this IEnumerable<T> source, Func<T, bool> match) =>
        source.Where(match).First();

    public static T? FirstOrDefault<T>(this IEnumerable<T> source)
    {
        foreach (T item in source) return item;
        return default;
    }

    public static T? FirstOrDefault<T>(
        this IEnumerable<T> source, Func<T, bool> match) =>
        source.Where(match).FirstOrDefault();

    public static T Last<T>(this IEnumerable<T> source)
    {
        T[] items = source.ToArray();
        return items.Length > 0 ? items[items.Length - 1] : throw Empty;
    }

    public static T? LastOrDefault<T>(this IEnumerable<T> source)
    {
        T[] items = source.ToArray();
        return items.Length > 0 ? items[items.Length - 1] : default;
    }

    public static A Aggregate<T, A>(
        this IEnumerable<T> source, A start, Func<A, T, A> join)
    {
        foreach (T item in source) start = join(start, item);
        return start;
    }

    public static T Aggregate<T>(
        this IEnumerable<T> source, Func<T, T, T> join)
    {
        T[] items = source.ToArray();
        if (items.Length == 0) throw Empty;
        for (int i = 1; i < items.Length; i++)
            items[0] = join(items[0], items[i]);
        return items[0];
    }

    public static int Sum(this IEnumerable<int> source)
    {
        int sum = 0;
        foreach (int value in source) checked { sum += value; }
        return sum;
    }

    public static double Sum(this IEnumerable<double> source)
    {
        double sum = 0;
        foreach (double value in source) sum += value;
        return sum;
    }

    public static int Sum<T>(
        this IEnumerable<T> source, Func<T, int> value) =>
        source.Select(value).Sum();

    public static double Sum<T>(
        this IEnumerable<T> source, Func<T, double> value) =>
        source.Select(value).Sum();

    public static double Average(this IEnumerable<int> source) =>
        source.Select(value => (double)value).Average();

    public static double Average(this IEnumerable<double> source)
    {
        double sum = 0;
        long count = 0;
        foreach (double value in source)
        {
            sum += value;
            count++;
        }
        return count > 0 ? sum / count : throw Empty;
    }

    public static double Average<T>(
        this IEnumerable<T> source, Func<T, double> value) =>
        source.Select(value).Average();

    public static T Min<T>(this IEnumerable<T> source) =>
        source.Aggregate(
            (a, b) => Comparer<T>.Default.Compare(b, a) < 0 ? b : a);

    public static T Max<T>(this IEnumerable<T> source) =>
        source.Aggregate(
            (a, b) => Comparer<T>.Default.Compare(b, a) > 0 ? b : a);

    public static int Min(this IEnumerable<int> source) => Min<int>(source);
    public static int Max(this IEnumerable<int> source) => Max<int>(source);
    public static double Min(this IEnumerable<double> source) =>
        Min<double>(source);
    public static double Max(this IEnumerable<double> source) =>
        Max<double>(source);

    public static R Min<T, R>(
        this IEnumerable<T> source, Func<T, R> value) =>
        Min<R>(source.Select(value));

    public static R Max<T, R>(
        this IEnumerable<T> source, Func<T, R> value) =>
        Max<R>(source.Select(value));

    public static int Min<T>(
        this IEnumerable<T> source, Func<T, int> value) =>
        Min<T, int>(source, value);

    public static int Max<T>(
        this IEnumerable<T> source, Func<T, int> value) =>
        Max<T, int>(source, value);

    public static double Min<T>(
        this IEnumerable<T> source, Func<T, double> value) =>
        Min<T, double>(source, value);

    public static double Max<T>(
        this IEnumerable<T> source, Func<T, double> value) =>
        Max<T, double>(source, value);

    public static T? MinBy<T, K>(
        this IEnumerable<T> source, Func<T, K> key) =>
        source.OrderBy(key).FirstOrDefault();

    public static T? MaxBy<T, K>(
        this IEnumerable<T> source, Func<T, K> key) =>
        source.OrderByDescending(key).FirstOrDefault();
}
