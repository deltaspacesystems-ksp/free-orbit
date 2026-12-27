#pragma warning disable CS8767, CS8714, CS0108

namespace Bcl.Collections
{
    public interface IEnumerator
    {
        object? Current { get; }
        bool MoveNext();
        void Reset();
    }

    public interface IEnumerable
    {
        IEnumerator GetEnumerator();
    }
}

namespace Bcl.Collections.Generic
{
    public interface IEnumerator<out T> : IEnumerator, IDisposable
    {
        new T Current { get; }
    }

    public interface IEnumerable<out T> : IEnumerable
    {
        new IEnumerator<T> GetEnumerator();
    }

    public interface IReadOnlyCollection<out T> : IEnumerable<T>
    {
        int Count { get; }
    }

    public interface IReadOnlyList<out T> : IReadOnlyCollection<T>
    {
        T this[int index] { get; }
    }

    public interface ICollection<T> : IEnumerable<T>
    {
        int Count { get; }
        void Add(T item);
        void Clear();
        bool Contains(T item);
        bool Remove(T item);
    }

    public interface IList<T> : ICollection<T>
    {
        T this[int index] { get; set; }
        int IndexOf(T item);
        void Insert(int index, T item);
        void RemoveAt(int index);
    }

    public interface IEqualityComparer<in T>
    {
        bool Equals(T? a, T? b);
        int GetHashCode(T value);
    }

    public interface IComparer<in T>
    {
        int Compare(T? a, T? b);
    }

    public class EqualityComparer<T> : IEqualityComparer<T>
    {
        public static EqualityComparer<T> Default { get; } = new();

        public virtual bool Equals(T? a, T? b) =>
            a is null ? b is null : b is not null && a.Equals(b);

        public virtual int GetHashCode(T value) =>
            value is null ? 0 : value.GetHashCode();
    }

    public class Comparer<T> : IComparer<T>
    {
        public static Comparer<T> Default { get; } = new();

        public virtual int Compare(T? a, T? b)
        {
            if (a is null) return b is null ? 0 : -1;
            if (b is null) return 1;
            return a is IComparable<T> typed
                ? typed.CompareTo(b)
                : ((IComparable)a).CompareTo(b);
        }
    }

    public struct KeyValuePair<K, V>(K key, V value)
    {
        public readonly K Key { get; } = key;
        public readonly V Value { get; } = value;

        public readonly void Deconstruct(out K key, out V value)
        {
            key = Key;
            value = Value;
        }

        public override readonly string ToString() => $"[{Key}, {Value}]";
    }

    /// <summary>
    /// Pierwsze Count miejsc tablicy: wyliczanie wspólne dla kolekcji.
    /// </summary>
    public struct ArrayEnumerator<T>(T[] items, int count) : IEnumerator<T>
    {
        int index = -1;

        public readonly T Current => items[index];
        readonly object? IEnumerator.Current => Current;
        public bool MoveNext() => ++index < count;
        public void Reset() => index = -1;
        public readonly void Dispose() { }
    }

    /// <summary>
    /// Tablica widziana przez interfejs; interpreter tworzy ją sam.
    /// </summary>
    public class ArrayView<T> : IList<T>, IReadOnlyList<T>
    {
        readonly T[] items = [];

        public int Count => items.Length;

        public T this[int index]
        {
            get => items[index];
            set => items[index] = value;
        }

        public IEnumerator<T> GetEnumerator() =>
            new ArrayEnumerator<T>(items, items.Length);
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public int IndexOf(T item)
        {
            for (int i = 0; i < items.Length; i++)
                if (EqualityComparer<T>.Default.Equals(items[i], item))
                    return i;
            return -1;
        }

        public bool Contains(T item) => IndexOf(item) >= 0;
        public void Add(T item) => throw Fixed;
        public void Clear() => throw Fixed;
        public bool Remove(T item) => throw Fixed;
        public void Insert(int index, T item) => throw Fixed;
        public void RemoveAt(int index) => throw Fixed;

        static NotSupportedException Fixed => new("The array has a fixed size");
    }

    public class List<T> : IList<T>, IReadOnlyList<T>
    {
        T[] items;
        int count;
        int version;

        public List() => items = [];
        public List(int capacity) => items = new T[capacity];

        public List(IEnumerable<T> source)
        {
            items = [];
            AddRange(source);
        }

        public int Count => count;
        public int Capacity
        {
            get => items.Length;
            set => Resize(value);
        }

        public T this[int index]
        {
            get => items[Checked(index)];
            set
            {
                items[Checked(index)] = value;
                version++;
            }
        }

        int Checked(int index) => index >= 0 && index < count
            ? index
            : throw new ArgumentOutOfRangeException(nameof(index));

        internal Span<T> AsSpan() => new(items, 0, count);

        internal void SetCount(int wanted)
        {
            if (wanted > items.Length) Resize(wanted);
            count = wanted;
            version++;
        }

        void Resize(int size)
        {
            var bigger = new T[size];
            for (int i = 0; i < count; i++) bigger[i] = items[i];
            items = bigger;
        }

        public void Add(T item)
        {
            if (count == items.Length) Resize(Math.Max(4, count * 2));
            items[count++] = item;
            version++;
        }

        public void AddRange(IEnumerable<T> source)
        {
            foreach (T item in source) Add(item);
        }

        public void Insert(int index, T item)
        {
            if (index < 0 || index > count)
                throw new ArgumentOutOfRangeException(nameof(index));
            Add(item);
            for (int i = count - 1; i > index; i--) items[i] = items[i - 1];
            items[index] = item;
        }

        public void RemoveAt(int index)
        {
            Checked(index);
            count--;
            for (int i = index; i < count; i++) items[i] = items[i + 1];
            items[count] = default!;
            version++;
        }

        public void RemoveRange(int index, int removed)
        {
            for (int i = 0; i < removed; i++) RemoveAt(index);
        }

        public bool Remove(T item)
        {
            int index = IndexOf(item);
            if (index >= 0) RemoveAt(index);
            return index >= 0;
        }

        public int RemoveAll(Predicate<T> match)
        {
            int kept = 0, before = count;
            for (int i = 0; i < before; i++)
                if (!match(items[i])) items[kept++] = items[i];
            for (int i = kept; i < before; i++) items[i] = default!;
            count = kept;
            version++;
            return before - kept;
        }

        public void Clear()
        {
            items = [];
            count = 0;
            version++;
        }

        public int IndexOf(T item)
        {
            for (int i = 0; i < count; i++)
                if (EqualityComparer<T>.Default.Equals(items[i], item))
                    return i;
            return -1;
        }

        public bool Contains(T item) => IndexOf(item) >= 0;

        public int FindIndex(Predicate<T> match)
        {
            for (int i = 0; i < count; i++) if (match(items[i])) return i;
            return -1;
        }

        public T? Find(Predicate<T> match) =>
            FindIndex(match) is >= 0 and var index ? items[index] : default;

        public bool Exists(Predicate<T> match) => FindIndex(match) >= 0;

        public List<T> FindAll(Predicate<T> match)
        {
            var found = new List<T>();
            for (int i = 0; i < count; i++)
                if (match(items[i])) found.Add(items[i]);
            return found;
        }

        public void ForEach(Action<T> action)
        {
            for (int i = 0; i < count; i++) action(items[i]);
        }

        public void Reverse()
        {
            for (int i = 0, j = count - 1; i < j; i++, j--)
                (items[i], items[j]) = (items[j], items[i]);
            version++;
        }

        public T[] ToArray()
        {
            var copy = new T[count];
            for (int i = 0; i < count; i++) copy[i] = items[i];
            return copy;
        }

        public void Sort() => Sort(Comparer<T>.Default.Compare);
        public void Sort(IComparer<T> comparer) => Sort(comparer.Compare);

        public void Sort(Comparison<T> compare)
        {
            Sorting.Sort(items, count, compare);
            version++;
        }

        public Enumerator GetEnumerator() => new(this);
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            readonly List<T> list;
            readonly int version;
            int index = -1;

            internal Enumerator(List<T> list)
            {
                this.list = list;
                version = list.version;
            }

            public readonly T Current => list.items[index];
            readonly object? IEnumerator.Current => Current;

            public bool MoveNext()
            {
                if (version != list.version)
                    throw new InvalidOperationException(
                        "The list changed during foreach");
                return ++index < list.count;
            }

            public void Reset() => index = -1;
            public readonly void Dispose() { }
        }
    }

    public static class Sorting
    {
        /// <summary>
        /// Sortuje pierwsze count miejsc przez scalanie. Równe elementy
        /// zostają w kolejności, czego .NET dla List.Sort nie obiecuje.
        /// </summary>
        public static void Sort<T>(T[] items, int count, Comparison<T> compare)
        {
            var other = new T[count];
            for (int width = 1; width < count; width *= 2)
            {
                for (int from = 0; from < count; from += 2 * width)
                    Merge(
                        items, other, from,
                        Math.Min(from + width, count),
                        Math.Min(from + 2 * width, count), compare);
                for (int i = 0; i < count; i++) items[i] = other[i];
            }
        }

        static void Merge<T>(
            T[] from, T[] to, int left, int middle, int end,
            Comparison<T> compare)
        {
            int right = middle;
            for (int i = left; i < end; i++)
            {
                bool useLeft = left < middle && (right >= end
                    || compare(from[left], from[right]) <= 0);
                to[i] = useLeft ? from[left++] : from[right++];
            }
        }
    }

    public interface IReadOnlyDictionary<K, V>
        : IReadOnlyCollection<KeyValuePair<K, V>>
    {
        V this[K key] { get; }
        bool ContainsKey(K key);
        bool TryGetValue(K key, out V value);
    }

    public interface IDictionary<K, V> : IEnumerable<KeyValuePair<K, V>>
    {
        V this[K key] { get; set; }
        void Add(K key, V value);
        bool ContainsKey(K key);
        bool Remove(K key);
        bool TryGetValue(K key, out V value);
    }

    /// <summary>
    /// Słownik, który zawsze wylicza się w kolejności dodawania, więc u
    /// każdego gracza tak samo.
    /// </summary>
    public class Dictionary<K, V>(IEqualityComparer<K>? comparer)
        : IDictionary<K, V>, IReadOnlyDictionary<K, V>
        where K : notnull
    {
        // Miejsce klucza w pairs plus jeden; zero = wolne. Rozmiar to potęga
        // dwójki, a kolizje idą na następne miejsca.
        int[] places = new int[8];
        KeyValuePair<K, V>[] pairs = new KeyValuePair<K, V>[4];
        int count;
        int version;
        readonly IEqualityComparer<K> comparer =
            comparer ?? EqualityComparer<K>.Default;

        public Dictionary() : this((IEqualityComparer<K>?)null) { }
        public Dictionary(int capacity) : this() { }

        public int Count => count;

        public V this[K key]
        {
            get => Find(key) is >= 0 and var index
                ? pairs[index].Value
                : throw new KeyNotFoundException($"There is no key {key}");
            set
            {
                int index = Find(key);
                if (index >= 0)
                {
                    pairs[index] = new(key, value);
                    return;
                }
                Append(key, value);
                version++;
            }
        }

        int Place(K key)
        {
            int mask = places.Length - 1;
            int hash = comparer.GetHashCode(key);
            int place = (hash ^ (hash >> 15)) & mask;
            while (places[place] != 0
                && !comparer.Equals(pairs[places[place] - 1].Key, key))
                place = (place + 1) & mask;
            return place;
        }

        int Find(K key) => key is null
            ? throw new ArgumentNullException(nameof(key))
            : places[Place(key)] - 1;

        void Append(K key, V value)
        {
            if (count == pairs.Length)
            {
                var bigger = new KeyValuePair<K, V>[count * 2];
                for (int i = 0; i < count; i++) bigger[i] = pairs[i];
                pairs = bigger;
                places = new int[count * 4];
                Index();
            }
            pairs[count++] = new(key, value);
            places[Place(key)] = count;
        }

        void Index()
        {
            for (int i = 0; i < places.Length; i++) places[i] = 0;
            for (int i = 0; i < count; i++) places[Place(pairs[i].Key)] = i + 1;
        }

        public void Add(K key, V value)
        {
            if (!TryAdd(key, value))
                throw new ArgumentException($"The key {key} is already there");
        }

        public bool TryAdd(K key, V value)
        {
            if (Find(key) >= 0) return false;
            Append(key, value);
            version++;
            return true;
        }

        public bool ContainsKey(K key) => Find(key) >= 0;

        public bool TryGetValue(K key, out V value)
        {
            int index = Find(key);
            value = index >= 0 ? pairs[index].Value : default!;
            return index >= 0;
        }

        public V? GetValueOrDefault(K key) =>
            TryGetValue(key, out V value) ? value : default;

        public bool Remove(K key) => Remove(key, out _);

        // shortcut: usuwanie przesuwa resztę, żeby zachować kolejność;
        // zmienić, gdy mody będą trzymać tysiące kluczy.
        public bool Remove(K key, out V value)
        {
            int index = Find(key);
            value = index >= 0 ? pairs[index].Value : default!;
            if (index < 0) return false;
            count--;
            for (int i = index; i < count; i++) pairs[i] = pairs[i + 1];
            pairs[count] = default;
            Index();
            version++;
            return true;
        }

        public void Clear()
        {
            pairs = new KeyValuePair<K, V>[4];
            places = new int[8];
            count = 0;
            version++;
        }

        public KeyCollection Keys => new(this);
        public ValueCollection Values => new(this);

        public class KeyCollection : IReadOnlyCollection<K>
        {
            readonly Dictionary<K, V> owner;
            internal KeyCollection(Dictionary<K, V> owner) =>
                this.owner = owner;

            public int Count => owner.count;

            public Enumerator GetEnumerator() => new(owner);
            IEnumerator<K> IEnumerable<K>.GetEnumerator() =>
                GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public struct Enumerator : IEnumerator<K>
            {
                Dictionary<K, V>.Enumerator place;
                internal Enumerator(Dictionary<K, V> owner) =>
                    place = owner.GetEnumerator();

                public readonly K Current => place.Current.Key;
                readonly object? IEnumerator.Current => Current;
                public bool MoveNext() => place.MoveNext();
                public void Reset() => place.Reset();
                public readonly void Dispose() { }
            }
        }

        public class ValueCollection : IReadOnlyCollection<V>
        {
            readonly Dictionary<K, V> owner;
            internal ValueCollection(Dictionary<K, V> owner) =>
                this.owner = owner;

            public int Count => owner.count;

            public Enumerator GetEnumerator() => new(owner);
            IEnumerator<V> IEnumerable<V>.GetEnumerator() =>
                GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public struct Enumerator : IEnumerator<V>
            {
                Dictionary<K, V>.Enumerator place;
                internal Enumerator(Dictionary<K, V> owner) =>
                    place = owner.GetEnumerator();

                public readonly V Current => place.Current.Value;
                readonly object? IEnumerator.Current => Current;
                public bool MoveNext() => place.MoveNext();
                public void Reset() => place.Reset();
                public readonly void Dispose() { }
            }
        }

        public Enumerator GetEnumerator() => new(this);

        IEnumerator<KeyValuePair<K, V>>
            IEnumerable<KeyValuePair<K, V>>.GetEnumerator() =>
            GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<KeyValuePair<K, V>>
        {
            readonly Dictionary<K, V> dictionary;
            readonly int version;
            int index = -1;

            internal Enumerator(Dictionary<K, V> dictionary)
            {
                this.dictionary = dictionary;
                version = dictionary.version;
            }

            public readonly KeyValuePair<K, V> Current =>
                dictionary.pairs[index];
            readonly object? IEnumerator.Current => Current;

            public bool MoveNext()
            {
                if (version != dictionary.version)
                    throw new InvalidOperationException(
                        "The dictionary changed during foreach");
                return ++index < dictionary.count;
            }

            public void Reset() => index = -1;
            public readonly void Dispose() { }
        }
    }

    public class KeyNotFoundException(string? message)
        : SystemException(message)
    {
        public KeyNotFoundException() : this(null) { }
    }

    public class HashSet<T> : IEnumerable<T>, IReadOnlyCollection<T>
        where T : notnull
    {
        readonly Dictionary<T, bool> items = new();

        public HashSet() { }

        public HashSet(IEnumerable<T> source)
        {
            foreach (T item in source) Add(item);
        }

        public int Count => items.Count;
        public bool Add(T item) => items.TryAdd(item, true);
        public bool Contains(T item) => items.ContainsKey(item);
        public bool Remove(T item) => items.Remove(item);
        public void Clear() => items.Clear();

        public Enumerator GetEnumerator() => new(items);
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            Dictionary<T, bool>.Enumerator place;
            internal Enumerator(Dictionary<T, bool> items) =>
                place = items.GetEnumerator();

            public readonly T Current => place.Current.Key;
            readonly object? IEnumerator.Current => Current;
            public bool MoveNext() => place.MoveNext();
            public void Reset() => place.Reset();
            public readonly void Dispose() { }
        }
    }

    public class Queue<T> : IEnumerable<T>, IReadOnlyCollection<T>
    {
        T[] items = new T[4];
        int first;
        int count;

        public Queue() { }

        public Queue(IEnumerable<T> source)
        {
            foreach (T item in source) Enqueue(item);
        }

        public int Count => count;

        public void Enqueue(T item)
        {
            if (count == items.Length)
            {
                T[] copy = ToArray();
                items = new T[count * 2];
                for (int i = 0; i < count; i++) items[i] = copy[i];
                first = 0;
            }
            items[(first + count++) % items.Length] = item;
        }

        public T Peek() => count > 0
            ? items[first]
            : throw new InvalidOperationException("The queue is empty");

        public T Dequeue()
        {
            T item = Peek();
            items[first] = default!;
            first = (first + 1) % items.Length;
            count--;
            return item;
        }

        public bool TryDequeue(out T item)
        {
            bool any = count > 0;
            item = any ? Dequeue() : default!;
            return any;
        }

        public void Clear()
        {
            items = new T[4];
            first = count = 0;
        }

        public T[] ToArray()
        {
            var copy = new T[count];
            for (int i = 0; i < count; i++)
                copy[i] = items[(first + i) % items.Length];
            return copy;
        }

        public Enumerator GetEnumerator() => new(ToArray());
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            ArrayEnumerator<T> place;
            internal Enumerator(T[] items) => place = new(items, items.Length);

            public readonly T Current => place.Current;
            readonly object? IEnumerator.Current => Current;
            public bool MoveNext() => place.MoveNext();
            public void Reset() => place.Reset();
            public readonly void Dispose() { }
        }
    }

    public class Stack<T> : IEnumerable<T>, IReadOnlyCollection<T>
    {
        readonly List<T> items = new();

        public Stack() { }

        public Stack(IEnumerable<T> source)
        {
            foreach (T item in source) Push(item);
        }

        public int Count => items.Count;
        public void Push(T item) => items.Add(item);

        public T Peek() => items.Count > 0
            ? items[items.Count - 1]
            : throw new InvalidOperationException("The stack is empty");

        public T Pop()
        {
            T item = Peek();
            items.RemoveAt(items.Count - 1);
            return item;
        }

        public bool TryPop(out T item)
        {
            bool any = items.Count > 0;
            item = any ? Pop() : default!;
            return any;
        }

        public void Clear() => items.Clear();

        public T[] ToArray()
        {
            var copy = new T[items.Count];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = items[copy.Length - 1 - i];
            return copy;
        }

        public Enumerator GetEnumerator() => new(ToArray());
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<T>
        {
            ArrayEnumerator<T> place;
            internal Enumerator(T[] items) => place = new(items, items.Length);

            public readonly T Current => place.Current;
            readonly object? IEnumerator.Current => Current;
            public bool MoveNext() => place.MoveNext();
            public void Reset() => place.Reset();
            public readonly void Dispose() { }
        }
    }
}
