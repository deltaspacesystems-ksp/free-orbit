using System.Text;

namespace Kosmos.Checks;

/// <summary>
/// Przegląd języka C#. Ten sam plik jest w grze, gdzie działa zwyczajnie,
/// i w modzie testowym, gdzie wykonuje go interpreter. Oba wyniki muszą być
/// identyczne.
/// </summary>
public static class Language
{
    /// <summary>Wyniki wszystkich prób, po jednym w linii.</summary>
    public static string Results()
    {
        var lines = new List<string>();
        void Add(string name, object? result) =>
            lines.Add($"{name}: {result}");

        Add("całkowite", Integers(7, -3));
        Add("bez znaku", Unsigned(4_000_000_000, 3));
        Add("ułamki", Fractions(0.1, 0.2f));
        Add("NaN", Comparisons(double.NaN, 1));
        Add("zamiany", Conversions(300.7, -1));
        Add("checked", Overflow(int.MaxValue));
        Add("teksty", Texts("Żółw", 'x'));
        Add("formaty", Formats(1234.5678, 42));
        Add("switch", string.Join(",", Names().Select(Switched)));
        Add("struktury", Structs());
        Add("ref i out", References());
        Add("tablice", Arrays());
        Add("listy", Lists());
        Add("słowniki", Dictionaries());
        Add("LINQ", Queries());
        Add("dziedziczenie", Inheritance());
        Add("interfejsy", Interfaces());
        Add("generyki", Generics());
        Add("delegaty", Delegates());
        Add("zdarzenia", Events());
        Add("yield", Iterators());
        Add("wyjątki", Exceptions());
        Add("rekordy", Records());
        Add("nullable", Nullables(null) + Nullables(5));
        Add("krotki", Tuples());
        Add("wyliczenia", Enums());
        Add("wzorce", string.Join(",", Shapes().Select(Pattern)));
        Add("statyczne", $"{Counter.First} {Counter.Next()} {Counter.Next()}");
        Add("rekurencja", $"{Fibonacci(15)} {Ackermann(2, 3)}");
        Add("goto", Jumps());
        Add("bity", Bits(0x12345678, 0x9ABCDEF012345678));
        return string.Join("\n", lines);
    }

    static string Integers(int a, int b) =>
        $"{a / b} {a % b} {a * b} {-a} {~a} {a << 3} {b >> 1} {b >>> 28} "
        + $"{a & 5} {a | 8} {a ^ 3} {int.MaxValue + a} "
        + $"{(long)a * int.MaxValue}";

    static string Unsigned(uint a, uint b) =>
        $"{a / b} {a % b} {a + a} {a > b} {(long)a} {(int)a} {(double)a} "
        + $"{(ulong)a * a} {a >> 4} {(ulong.MaxValue / b)}";

    static string Fractions(double a, float b) =>
        $"{a + b} {a * 3} {b * 3} {(float)a == b / 2} {a % 0.03} {1 / a} "
        + $"{Math.Sqrt(a)} {Math.Max(a, b)} {Math.Abs(-a)} {-0.0} "
        + $"{Math.Round(2.5)} {Math.Floor(-a)} {1e300 * 1e10} {b + 1}";

    static string Comparisons(double a, double b)
    {
        int bits = 0;
        if (a < b)  bits |= 1;
        if (a > b)  bits |= 2;
        if (a <= b) bits |= 4;
        if (a >= b) bits |= 8;
        if (a.Equals(a)) bits |= 16;
        if (!(a < b)) bits |= 32;
        if (!(a >= b)) bits |= 64;
        if (a != b) bits |= 128;
        return $"{bits} {double.IsNaN(a)} {a < b} {!(a > b)}";
    }

    static string Conversions(double a, int b) =>
        $"{(int)a} {(byte)(int)a} {(sbyte)(b - 80)} "
        + $"{(short)(b + 70000)} {(uint)b} "
        + $"{(ulong)b} {(char)66} {(int)'a'} {(float)a} {(long)-a} "
        + $"{(byte)b} {(ushort)b} {(double)(float)0.1} {(int)-2.9f}";

    static string Overflow(int a)
    {
        string result = "";
        try
        {
            result += checked(a + 1);
        }
        catch (OverflowException)
        {
            result += "dodawanie ";
        }
        try
        {
            result += checked((byte)a);
        }
        catch (OverflowException)
        {
            result += "byte ";
        }
        return result + checked((byte)(a & 255));
    }

    static string Texts(string text, char letter)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 3; i++) builder.Append(i).Append(letter);
        builder.Append(true).Append(2.5).Append('\n');
        string all = text + letter + 1 + 2.5 + true + null + "koniec";
        return $"{all} {text.Length} {text[1]} {text.ToUpper()} "
            + $"{text.Substring(1, 2)} {text[1..]} {text.IndexOf('w')} "
            + $"{text.Contains("ół")} {text.Replace("ó", "oo")} "
            + $"{"a,b,,c".Split(',').Length} {"  x ".Trim()}| "
            + $"{text == "Żółw"} {text != "żółw"} {string.IsNullOrEmpty("")} "
            + $"{"ab".PadLeft(5)} {"7".PadLeft(3, '0')} {builder} "
            + $"{text.StartsWith("Ż")} {text.EndsWith("x")} "
            + $"{string.Join("-", 1, 2, 3)} {new string('=', 4)}";
    }

    static string Formats(double a, int b) =>
        $"{a:F1} {a:F0} {a:E2} {a:0.00} {b:X} {b:D5} [{b,6}] [{b,-6}] "
        + $"[{a,10:F2}] {string.Format("{0}+{1:F1}={2}", b, a, "?")} "
        + $"{a.ToString("F3")} {b.ToString()} {{}}";

    static string[] Names() =>
        ["zero", "jeden", "dwa", "trzy", "cztery", "pięć", "sześć", "siedem"];

    static int Switched(string name) => name switch
    {
        "zero"   => 0,
        "jeden"  => 1,
        "dwa"    => 2,
        "trzy"   => 3,
        "cztery" => 4,
        "pięć"   => 5,
        "sześć"  => 6,
        _        => -1,
    };

    struct Point(double x, double y)
    {
        public double X = x, Y = y;
        public void Move(double by) => X += by;
        public readonly double Length => Math.Sqrt(X * X + Y * Y);
        public static Point operator +(Point a, Point b) =>
            new(a.X + b.X, a.Y + b.Y);
        public override readonly string ToString() => $"<{X};{Y}>";
    }

    struct Line
    {
        public Point From, To;
        public int Width;
    }

    sealed class Holder
    {
        public Line Line;
        public readonly Point Fixed = new(1, 1);
    }

    static string Structs()
    {
        var a = new Point(3, 4);
        Point b = a;
        b.Move(10);
        var holder = new Holder();
        holder.Line.From = a;
        holder.Line.To.Y = 5;
        holder.Line.From.Move(1);
        holder.Fixed.Move(5);
        Line copy = holder.Line;
        copy.To.Y = 6;
        copy.Width++;
        Point[] many = [a, b, default];
        many[2].Move(2);
        many[0] = many[2];
        many[2].Move(2);
        ref Point aimed = ref many[1];
        aimed = new(7, 7);
        aimed.Move(1);
        object boxed = a;
        a.Move(100);
        var list = new List<Point> { a };
        Point taken = list[0];
        taken.Move(1);
        return $"{a} {b} {a.Length:F2} {holder.Line.From} {holder.Line.To} "
            + $"{copy.To} {holder.Fixed} {many[0]} {many[1]} {many[2]} "
            + $"{boxed} {(Point)boxed + b} {list[0]} {copy.Width} "
            + $"{boxed.Equals(new Point(3, 4))}";
    }

    static void Swap<T>(ref T a, ref T b) => (a, b) = (b, a);

    static bool Halve(int value, out int half)
    {
        half = value / 2;
        return value % 2 == 0;
    }

    static double Sum(in Point point) => point.X + point.Y;

    static string References()
    {
        int a = 1, b = 2;
        Swap(ref a, ref b);
        string c = "c", d = "d";
        Swap(ref c, ref d);
        bool even = Halve(9, out int half);
        int[] numbers = [5, 6];
        Swap(ref numbers[0], ref numbers[1]);
        numbers[0]++;
        numbers[1] *= 3;
        return $"{a}{b}{c}{d} {even} {half} {numbers[0]} {numbers[1]} "
            + $"{Sum(new(1, 2))}";
    }

    static string Arrays()
    {
        int[] primes = [2, 3, 5, 7, 11, 13];
        double[] halves = [0.5, 1.5, 2.5, 3.5];
        byte[] bytes = [1, 2, 250];
        bytes[2] += 10;
        int[][] nested = [[1], [2, 3], []];
        string[] empty = new string[2];
        int sum = 0;
        foreach (int prime in primes) sum += prime;
        foreach (int[] row in nested) sum += row.Length;
        string caught = "";
        try
        {
            primes[sum] = 1;
        }
        catch (IndexOutOfRangeException)
        {
            caught = "poza";
        }
        return $"{sum} {halves[3]} {bytes[2]} {nested[1][1]} "
            + $"{empty[0] == null} {caught} {primes[^1]} {primes.Length} "
            + $"{string.Join("+", primes[1..^2])}";
    }

    static string Lists()
    {
        List<int> list = [5, 3, 9];
        list.Add(1);
        list.AddRange([8, 7]);
        list.Insert(1, 100);
        list.Remove(9);
        list.RemoveAt(0);
        list.Sort();
        string sorted = string.Join(",", list);
        list.Sort((a, b) => b.CompareTo(a));
        list.RemoveAll(value => value % 2 == 0);
        var queue = new Queue<int>();
        for (int i = 0; i < 6; i++)
        {
            queue.Enqueue(i);
            if (i % 2 == 1) queue.Dequeue();
        }
        var stack = new Stack<string>(); stack.Push("a"); stack.Push("b");
        var set = new HashSet<int> { 1, 2, 1 };
        string changed = "";
        try
        {
            foreach (int value in list) list.Add(value);
        }
        catch (InvalidOperationException)
        {
            changed = "zmiana";
        }
        return $"{sorted} {string.Join(",", list)} {list.Contains(3)} "
            + $"{list.IndexOf(1)} {string.Join(",", queue)} {stack.Pop()} "
            + $"{stack.Count} {set.Count} {set.Contains(2)} {changed}";
    }

    static string Dictionaries()
    {
        var ages = new Dictionary<string, int> { ["Ola"] = 30, ["Jan"] = 40 };
        ages["Ola"]++;
        ages.Add("Ada", 20);
        for (int i = 0; i < 20; i++) ages[$"n{i}"] = i;
        string found = ages.TryGetValue("Jan", out int age) ? $"{age}" : "?";
        string text = "";
        foreach (var (name, value) in ages)
            if (value > 18) text += $"{name}={value};";
        var byPoint = new Dictionary<(int, int), string> { [(1, 2)] = "tak" };
        foreach (int age2 in ages.Values) age += age2;
        foreach (string key in ages.Keys) age += key.Length;
        foreach (int value in new HashSet<int> { 4, 5, 4 }) age += value;
        foreach (int value in new Queue<int>([1, 2])) age = age * 2 + value;
        foreach (int value in new Stack<int>([1, 2])) age = age * 2 + value;
        foreach (string key in ages.Keys.OrderBy(k => k.Length).Take(2))
            ages[key] += age;
        string missing = "";
        try
        {
            missing += ages["nikt"];
        }
        catch (KeyNotFoundException)
        {
            missing = "brak";
        }
        return $"{text} {found} {age} {ages["Ola"]} {ages.Count} "
            + $"{ages.ContainsKey("Ada")} "
            + $"{byPoint[(1, 2)]} {missing} {ages.Remove("Ada")} "
            + $"{ages.Remove("Ada")}";
    }

    static string Queries()
    {
        int[] numbers = [4, 8, 15, 16, 23, 42];
        IEnumerable<int> even = numbers.Where(n => n % 2 == 0);
        string[] words = ["kot", "pies", "mysz", "lis"];
        var groups = words
            .GroupBy(word => word.Length)
            .Select(group => $"{group.Key}:{string.Join("+", group)}");
        return $"{even.Sum()} {numbers.Average():F2} {numbers.Max()} "
            + $"{numbers.Min(n => n * 2)} {numbers.Skip(1).Take(2).Count()} "
            + $"{string.Join(" ", words.OrderBy(w => w.Length)
                .ThenByDescending(w => w))} "
            + $"{string.Join(" ", groups)} {words.First(w => w[0] == 'm')} "
            + $"{words.Any(w => w == "kot")} {words.All(w => w.Length > 3)} "
            + $"{Enumerable.Range(1, 5).Aggregate(1, (a, b) => a * b)} "
            + $"{words.ToDictionary(w => w, w => w.Length)["pies"]} "
            + $"{numbers.Select((n, i) => n * i).Last()} "
            + $"{words.FirstOrDefault(w => w == "?") ?? "nic"} "
            + $"{string.Join(",", numbers.Reverse())}";
    }

    abstract class Animal(string name)
    {
        protected readonly string Name = name;
        public abstract string Sound();
        public virtual string Describe() => $"{Name} robi {Sound()}";
        public string Kind() => "zwierzę";
        public override string ToString() => $"[{Name}]";
    }

    class Dog(string name) : Animal(name)
    {
        public override string Sound() => "hau";
        public override string Describe() => base.Describe() + "!";
        public new string Kind() => "pies";
    }

    sealed class Puppy() : Dog("Reks")
    {
        public override string Sound() => base.Sound().ToUpper();
    }

    static string Inheritance()
    {
        Animal[] animals = [new Dog("Burek"), new Puppy()];
        string text = "";
        foreach (Animal animal in animals)
            text += $"{animal.Describe()} {animal.Kind()} {animal} ";
        Dog dog = (Dog)animals[1];
        return $"{text}{dog.Kind()} {animals[0] is Puppy} "
            + $"{animals[1] is Dog} {(animals[0] as Puppy) == null}";
    }

    interface IShape
    {
        double Area { get; }
        string Name() => $"kształt {Area}";
    }

    sealed record Square(double Side) : IShape
    {
        public double Area => Side * Side;
    }

    readonly record struct Circle(double Radius) : IShape, IComparable<Circle>
    {
        public double Area => 3 * Radius * Radius;
        string IShape.Name() => "koło";
        public int CompareTo(Circle other) => Radius.CompareTo(other.Radius);
    }

    static string Interfaces()
    {
        IShape[] shapes = [new Square(2), new Circle(1)];
        string text = "";
        foreach (IShape shape in shapes) text += $"{shape.Name()} ";
        IReadOnlyList<int> view = new[] { 3, 1, 2 };
        IEnumerable<object> objects = new List<string> { "a", "b" };
        List<Circle> circles = [new(3), new(1), new(2)];
        circles.Sort();
        return $"{text}{view.Count} {view[0]} {string.Join("", objects)} "
            + $"{circles[0].Radius}{circles[2].Radius} "
            + $"{Largest(3, 9, 4)} {Largest("b", "c", "a")}";
    }

    static T Largest<T>(params T[] values) where T : IComparable<T>
    {
        T best = values[0];
        foreach (T value in values)
            if (value.CompareTo(best) > 0) best = value;
        return best;
    }

    class Pair<A, B>(A first, B second)
    {
        public static int Made;
        public A First { get; } = first;
        public B Second { get; } = second;
        public Pair<B, A> Turned()
        {
            Made++;
            return new(Second, First);
        }
        public override string ToString() => $"{First}/{Second}";
    }

    static string Generics()
    {
        var pair = new Pair<int, string>(1, "jeden");
        Pair<string, int> turned = pair.Turned();
        turned.Turned().Turned();
        var deep = new Pair<Pair<int, string>, List<int>>(pair, [1, 2]);
        return $"{pair} {turned} {Pair<int, string>.Made} "
            + $"{Pair<string, int>.Made} {deep.First.Second} "
            + $"{deep.Second.Count} {Default<int>()} "
            + $"{Default<string>() == null} {Make<Holder>().Fixed}";
    }

    static T? Default<T>() => default;

    static T Make<T>() where T : class => (T)(object)new Holder();

    static string Delegates()
    {
        var adders = new List<Func<int, int>>();
        for (int i = 0; i < 3; i++)
        {
            int step = i;
            adders.Add(value => value + step * 10);
        }
        int total = 0;
        Action<int> add = value => total += value;
        add += value => total += value * 100;
        add(3);
        Func<double, double> root = Math.Sqrt;
        Func<string> text = new Dog("Azor").Describe;
        Predicate<int> odd = IsOdd;
        return $"{adders[0](1)} {adders[2](1)} {total} {root(16)} {text()} "
            + $"{odd(3)} {odd(4)}";
    }

    static bool IsOdd(int value) => value % 2 != 0;

    sealed class Button
    {
        public event Action<string>? Pressed;
        public void Press(string how) => Pressed?.Invoke(how);
    }

    static string Events()
    {
        var button = new Button();
        string log = "";
        void Listen(string how) => log += $"1{how} ";
        button.Press("cisza");
        button.Pressed += Listen;
        button.Pressed += how => log += $"2{how} ";
        button.Press("raz");
        button.Pressed -= Listen;
        button.Press("dwa");
        return log;
    }

    static IEnumerable<int> Count(int to, List<string> log)
    {
        try
        {
            for (int i = 0; i < to; i++)
            {
                if (i == 3) yield break;
                yield return i;
            }
        }
        finally
        {
            log.Add("koniec");
        }
    }

    static string Iterators()
    {
        var log = new List<string>();
        string text = "";
        foreach (int value in Count(10, log)) text += value;
        foreach (int value in Count(10, log))
        {
            text += value;
            if (value == 1) break;
        }
        return $"{text} {log.Count} {string.Join("", Count(2, log))}";
    }

    sealed class OwnException(string message, int code) : Exception(message)
    {
        public int Code => code;
    }

    sealed class Tracked(List<string> log, string name) : IDisposable
    {
        public void Dispose() => log.Add($"-{name}");
    }

    static int Risky(int how, List<string> log)
    {
        try
        {
            using var tracked = new Tracked(log, $"t{how}");
            try
            {
                if (how == 1) throw new OwnException("własny", 7);
                if (how == 2) return how / (how - 2);
                if (how == 3) return ((string?)null)!.Length;
                if (how == 4) return ((Dog)(object)new Button()).GetHashCode();
                return how;
            }
            catch (OwnException e)
            {
                log.Add($"{e.Message}{e.Code}");
                throw;
            }
            finally
            {
                log.Add("f1");
            }
        }
        catch (ArithmeticException)
        {
            log.Add("arytmetyka");
            return -2;
        }
        finally
        {
            log.Add("f2");
        }
    }

    static string Exceptions()
    {
        var log = new List<string>();
        for (int how = 0; how < 5; how++)
        {
            try
            {
                log.Add($"={Risky(how, log)}");
            }
            catch (NullReferenceException)
            {
                log.Add("null");
            }
            catch (Exception e)
            {
                log.Add(e is OwnException own ? $"własny{own.Code}" : "inny");
            }
        }
        try
        {
            try
            {
                throw new ArgumentException("pierwszy");
            }
            finally
            {
                Risky(2, log);
            }
        }
        catch (ArgumentException e)
        {
            log.Add(new InvalidOperationException("drugi", e)
                .InnerException!.Message);
        }
        return string.Join(" ", log);
    }

    record Person(string Name, int Age)
    {
        public string? Nick { get; init; }
    }

    static string Records()
    {
        var a = new Person("Ola", 30);
        Person b = a with { Age = 31 };
        var (name, age) = b;
        return $"{a} {b == a} {a == new Person("Ola", 30)} {name} {age} "
            + $"{(b with { Nick = "O" }).Nick} {new Circle(2)} "
            + $"{new Circle(2) == new Circle(2)} "
            + $"{a.GetHashCode() == new Person("Ola", 30).GetHashCode()}";
    }

    static string Nullables(int? value)
    {
        int? doubled = value * 2;
        object? boxed = value;
        Point? point = value > 1 ? new(1, 2) : null;
        return $"{value.HasValue} {doubled ?? -1} {boxed ?? "null"} "
            + $"{value.GetValueOrDefault(9)} {point?.X ?? 0} {value == 5} "
            + $"{(boxed is int number ? number : 0)} [{value}] ";
    }

    static (int Min, int Max) Range(IEnumerable<int> values) =>
        (values.Min(), values.Max());

    static string Tuples()
    {
        var (min, max) = Range([4, 2, 8]);
        (string Name, (int, int) Inner) nested = ("n", (1, 2));
        nested.Inner.Item2 = 5;
        var triple = (1, "b", 2.5);
        return $"{min} {max} {nested} {triple} {triple == (1, "b", 2.5)}";
    }

    enum Color
    {
        Red,
        Green = 5,
        Blue,
    }

    [Flags]
    enum Sides : byte
    {
        Left  = 1,
        Right = 2,
    }

    static string Enums()
    {
        Color color = Color.Green;
        color++;
        Sides sides = Sides.Left | Sides.Right;
        object boxed = color;
        return $"{color} {(int)color} {(Color)5} {(Color)77} {boxed} "
            + $"{sides.HasFlag(Sides.Right)} {(int)(sides & ~Sides.Left)} "
            + $"{color == Color.Blue} {boxed.Equals(Color.Blue)}";
    }

    static object[] Shapes() =>
        [new Square(3), new Circle(2), 5, 500, "tekst", 2.5, 'c', new int[2]];

    static string Pattern(object value) => value switch
    {
        Square { Side: > 2 } square => $"duży{square.Side}",
        Circle(var radius)          => $"koło{radius}",
        int and > 100               => "dużo",
        int number                  => $"liczba{number}",
        string { Length: 5 } text   => text,
        double or float             => "ułamek",
        int[] and [0, ..]           => "tablica",
        _                           => "inne",
    };

    static class Counter
    {
        static int count;
        public static readonly string First;
        static Counter()
        {
            First = $"start{count}";
            count = 10;
        }
        public static int Next() => ++count;
    }

    static int Fibonacci(int n) =>
        n < 2 ? n : Fibonacci(n - 1) + Fibonacci(n - 2);

    static int Ackermann(int m, int n) => m == 0 ? n + 1
        : Ackermann(m - 1, n == 0 ? 1 : Ackermann(m, n - 1));

    static int Jumps()
    {
        int found = 0;
        for (int i = 1; i < 50; i++)
        {
            for (int j = 1; j < 50; j++)
            {
                if (i * j == 42 && i > 5)
                {
                    found = i * 100 + j;
                    goto done;
                }
                if (j > i) continue;
            }
        }
    done:
        do found--; while (found % 10 != 0);
        return found;
    }

    static string Bits(uint a, ulong b)
    {
        uint hash = 2166136261;
        for (int i = 0; i < 4; i++)
            hash = (hash ^ (a >> i * 8 & 255)) * 16777619;
        ulong state = b;
        for (int i = 0; i < 5; i++)
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
        }
        return $"{hash} {state} {(int)a << 5} {-1L >>> 60} {b % 1000}";
    }
}
