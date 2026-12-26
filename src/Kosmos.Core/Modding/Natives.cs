using System.Globalization;
using System.Reflection.Metadata;

namespace Kosmos.Modding;

/// <summary>
/// Funkcje gry w miejsce tych z .NET, których mod nie ma skąd wziąć: teksty,
/// sinusy, delegaty. Czego nie ma tu ani w FreeOrbit.Api, tego mod nie użyje,
/// więc nie ma też dostępu do plików, sieci ani systemu.
/// </summary>
static partial class Natives
{
    // Klucz: "typ::metoda/liczba parametrów"; * to każda liczba i wyliczenie.
    static readonly Dictionary<string, Native> Table = Strings()
        .Concat(Numbers())
        .Concat(Objects())
        .Concat(Helpers())
        .Concat(GameFunctions())
        .ToDictionary(entry => entry.Name, entry => entry.Native);

    /// <summary>Funkcja albo null, gdy takiej nie ma.</summary>
    public static Native? Find(string type, string method, int parameters) =>
        Table.GetValueOrDefault($"{type}::{method}/{parameters}");

    /// <summary>Klasa, w której kompilator trzyma swoje pomocnicze metody.
    /// </summary>
    public const string CompilerHelpers = "<PrivateImplementationDetails>";

    static readonly HashSet<string> Types =
        [.. Table.Keys.Select(key => key[..key.IndexOf("::")])];

    /// <summary>Czy gra ma choć jedną funkcję tego typu.</summary>
    public static bool Knows(string type) => Types.Contains(type);

    static Value Of(Machine machine, string text)
    {
        machine.Charge(text.Length);
        return Value.From(text);
    }

    static IEnumerable<(string Name, Native Native)> Strings()
    {
        const string S = "System.String::";
        Native concat = (machine, _, a) =>
        {
            string result = "";
            foreach (Value part in a) result += machine.Text(part.Ref);
            return Of(machine, result);
        };
        yield return ($"{S}Concat/2", concat);
        yield return ($"{S}Concat/3", concat);
        yield return ($"{S}Concat/4", concat);
        yield return ($"{S}Concat/1", (machine, _, a) => Join(machine, "",
            a[0]));
        yield return ($"{S}Join/2", (machine, method, a) => Join(
            machine, Piece(method, 0, a[0]), a[1]));

        Native format = (machine, _, a) => Of(
            machine,
            machine.Format(
                a[0].Text,
                a.Length == 2 && a[1].Ref is ArrayInstance list
                    ? list.Items
                    : a[1..]));
        yield return ($"{S}Format/2", format);
        yield return ($"{S}Format/3", format);
        yield return ($"{S}Format/4", format);

        yield return ($"{S}get_Length/0", (_, _, a) =>
            Value.From(a[0].Text.Length));
        yield return ($"{S}get_Chars/1", (_, _, a) =>
            Value.From(a[0].Text[a[1].Int]));
        yield return ($"{S}op_Equality/2", (_, _, a) =>
            Value.From((string?)a[0].Ref == (string?)a[1].Ref));
        yield return ($"{S}op_Inequality/2", (_, _, a) =>
            Value.From((string?)a[0].Ref != (string?)a[1].Ref));
        yield return ($"{S}Equals/1", (_, _, a) =>
            Value.From(a[0].Text.Equals(a[1].Ref)));
        yield return ($"{S}Equals/2", (_, _, a) =>
            Value.From((string?)a[0].Ref == (string?)a[1].Ref));
        yield return ($"{S}CompareTo/1", (_, _, a) =>
            Value.From(string.CompareOrdinal(
                a[0].Text, (string?)a[1].Ref)));
        yield return ($"{S}Compare/2", (_, _, a) =>
            Value.From(string.CompareOrdinal(
                (string?)a[0].Ref, (string?)a[1].Ref)));
        yield return ($"{S}CompareOrdinal/2", (_, _, a) =>
            Value.From(string.CompareOrdinal(
                (string?)a[0].Ref, (string?)a[1].Ref)));
        yield return ($"{S}IsNullOrEmpty/1", (_, _, a) =>
            Value.From(string.IsNullOrEmpty((string?)a[0].Ref)));
        yield return ($"{S}IsNullOrWhiteSpace/1", (_, _, a) =>
            Value.From(string.IsNullOrWhiteSpace((string?)a[0].Ref)));

        yield return ($"{S}Substring/1", (machine, _, a) =>
            Of(machine, a[0].Text[a[1].Int..]));
        yield return ($"{S}Substring/2", (machine, _, a) =>
            Of(machine, a[0].Text.Substring(a[1].Int, a[2].Int)));
        yield return ($"{S}IndexOf/1", (_, method, a) =>
            Value.From(a[0].Text.IndexOf(
                Piece(method, 0, a[1]), StringComparison.Ordinal)));
        yield return ($"{S}Contains/1", (_, method, a) =>
            Value.From(a[0].Text.Contains(Piece(method, 0, a[1]))));
        yield return ($"{S}StartsWith/1", (_, method, a) =>
            Value.From(a[0].Text.StartsWith(
                Piece(method, 0, a[1]), StringComparison.Ordinal)));
        yield return ($"{S}EndsWith/1", (_, method, a) =>
            Value.From(a[0].Text.EndsWith(
                Piece(method, 0, a[1]), StringComparison.Ordinal)));
        yield return ($"{S}Replace/2", Replace);
        yield return ($"{S}Split/2", Split);
        yield return ($"{S}ToCharArray/0", (machine, method, a) =>
            Letters(machine, method, a[0].Text));

        foreach (var (name, change) in new (string, Func<string, string>)[]
        {
            ("ToUpper",          text => text.ToUpperInvariant()),
            ("ToUpperInvariant", text => text.ToUpperInvariant()),
            ("ToLower",          text => text.ToLowerInvariant()),
            ("ToLowerInvariant", text => text.ToLowerInvariant()),
            ("Trim",             text => text.Trim()),
            ("TrimStart",        text => text.TrimStart()),
            ("TrimEnd",          text => text.TrimEnd()),
            ("ToString",         text => text),
        })
            yield return ($"{S}{name}/0", (machine, _, a) =>
                Of(machine, change(a[0].Text)));

        foreach (int count in new[] { 1, 2 })
        {
            yield return ($"{S}PadLeft/{count}", (machine, _, a) =>
                Of(machine, a[0].Text.PadLeft(
                    Width(machine, a[1]), Filling(a))));
            yield return ($"{S}PadRight/{count}", (machine, _, a) =>
                Of(machine, a[0].Text.PadRight(
                    Width(machine, a[1]), Filling(a))));
        }

        yield return ($"{S}.ctor/2", (machine, _, a) =>
            Of(machine, new string(
                (char)a[0].Bits, Width(machine, a[1]))));
        yield return ($"{S}.ctor/1", (machine, _, a) => Of(
            machine,
            string.Concat(((ArrayInstance)a[0].Ref!).Items
                .Select(letter => (char)letter.Bits))));
    }

    // Limit pamięci liczy się przed pracą, nie po niej.
    static int Width(Machine machine, Value width)
    {
        machine.Charge(Math.Max(width.Int, 0));
        return width.Int;
    }

    static char Filling(Span<Value> a) => a.Length > 2 ? (char)a[2].Bits : ' ';

    // Parametr string albo char.
    static string Piece(ModMethod method, int parameter, Value value) =>
        method.Parameters[parameter].Kind == Kind.Char
            ? ((char)value.Bits).ToString()
            : value.Text;

    static Value Join(Machine machine, string separator, Value list)
    {
        var texts = new List<string>();
        foreach (Value item in ((ArrayInstance)list.Ref!).Items)
        {
            texts.Add(machine.Text(item.Ref));
            machine.Charge(texts[^1].Length + separator.Length);
        }
        return Value.From(string.Join(separator, texts));
    }

    static Value Replace(Machine machine, ModMethod method, Span<Value> a)
    {
        string text = a[0].Text;
        string old = Piece(method, 0, a[1]);
        string with = a[2].Ref == null && method.Parameters[1].Kind == Kind.Ref
            ? ""
            : Piece(method, 1, a[2]);
        machine.Charge((long)text.Length / Math.Max(old.Length, 1)
            * with.Length + text.Length);
        return Value.From(text.Replace(old, with, StringComparison.Ordinal));
    }

    static Value Split(Machine machine, ModMethod method, Span<Value> a)
    {
        string text = a[0].Text;
        string[] parts = text.Split(
            Piece(method, 0, a[1]), (StringSplitOptions)a[2].Int);
        ArrayInstance result = machine.NewArray(method.Result, parts.Length);
        machine.Charge(text.Length);
        for (int i = 0; i < parts.Length; i++)
            result.Items[i] = Value.From(parts[i]);
        return Value.From(result);
    }

    static Value Letters(Machine machine, ModMethod method, string text)
    {
        ArrayInstance result = machine.NewArray(method.Result, text.Length);
        for (int i = 0; i < text.Length; i++)
            result.Items[i] = Value.From(text[i]);
        return Value.From(result);
    }

    static IEnumerable<(string Name, Native Native)> Numbers()
    {
        foreach (var (name, function) in new (string, Func<double, double>)[]
        {
            ("Sqrt",     Math.Sqrt),
            ("Cbrt",     Portable.Cbrt),
            ("Sin",      Portable.Sin),
            ("Cos",      Portable.Cos),
            ("Tan",      Portable.Tan),
            ("Asin",     Portable.Asin),
            ("Acos",     Portable.Acos),
            ("Atan",     Portable.Atan),
            ("Sinh",     Portable.Sinh),
            ("Cosh",     Portable.Cosh),
            ("Tanh",     Portable.Tanh),
            ("Exp",      Portable.Exp),
            ("Log",      Portable.Log),
            ("Log2",     Portable.Log2),
            ("Log10",    Portable.Log10),
            ("Floor",    Math.Floor),
            ("Ceiling",  Math.Ceiling),
            ("Truncate", Math.Truncate),
            ("Round",    Math.Round),
        })
        {
            yield return ($"System.Math::{name}/1", (_, _, a) =>
                Value.From(function(a[0].Double)));
            yield return ($"System.MathF::{name}/1", (_, _, a) =>
                Value.From((float)function(a[0].Single)));
        }
        yield return ("System.Math::Atan2/2", (_, _, a) =>
            Value.From(Portable.Atan2(a[0].Double, a[1].Double)));
        yield return ("System.Math::Pow/2", (_, _, a) =>
            Value.From(Portable.Pow(a[0].Double, a[1].Double)));
        yield return ("System.Math::Round/2", (_, _, a) =>
            Value.From(Math.Round(a[0].Double, a[1].Int)));

        yield return ("System.Double::IsNaN/1", (_, _, a) =>
            Value.From(double.IsNaN(a[0].Double)));
        yield return ("System.Double::IsFinite/1", (_, _, a) =>
            Value.From(double.IsFinite(a[0].Double)));
        yield return ("System.Double::IsInfinity/1", (_, _, a) =>
            Value.From(double.IsInfinity(a[0].Double)));
        yield return ("System.Int32::Parse/1", (_, _, a) =>
            Value.From(int.Parse(
                a[0].Text, CultureInfo.InvariantCulture)));
        yield return ("System.Double::Parse/1", (_, _, a) =>
            Value.From(double.Parse(
                a[0].Text, CultureInfo.InvariantCulture)));
        foreach (var (name, test) in new (string, Func<char, bool>)[]
        {
            ("IsDigit",         char.IsDigit),
            ("IsLetter",        char.IsLetter),
            ("IsLetterOrDigit", char.IsLetterOrDigit),
            ("IsWhiteSpace",    char.IsWhiteSpace),
            ("IsUpper",         char.IsUpper),
            ("IsLower",         char.IsLower),
        })
            yield return ($"System.Char::{name}/1", (_, _, a) =>
                Value.From(test((char)a[0].Bits)));
        yield return ("System.Char::ToUpperInvariant/1", (_, _, a) =>
            Value.From(char.ToUpperInvariant((char)a[0].Bits)));
        yield return ("System.Char::ToLowerInvariant/1", (_, _, a) =>
            Value.From(char.ToLowerInvariant((char)a[0].Bits)));

        // Na liczbie "this" jest adresem.
        yield return ("*::ToString/0", (machine, method, a) =>
            Of(machine, Machine.Number(method.Owner, a[0].Target, null)));
        yield return ("*::ToString/1", (machine, method, a) =>
            Of(machine, Machine.Number(
                method.Owner, a[0].Target, (string?)a[1].Ref)));
        yield return ("*::GetHashCode/0", (machine, method, a) =>
            Value.From(machine.HashOf(
                new Instance(method.Owner, [a[0].Target]))));
        yield return ("*::Equals/1", (machine, method, a) => Value.From(
            machine.AreEqual(
                new Instance(method.Owner, [a[0].Target]),
                Boxed(method, a[1]))));
        yield return ("*::CompareTo/1", (_, method, a) => Value.From(
            Compare(
                method.Owner.Kind, a[0].Target,
                method.Parameters[0].Kind == Kind.Ref
                    ? ((Instance)a[1].Ref!).Fields[0]
                    : a[1])));
        yield return ("System.Enum::HasFlag/1", (_, _, a) =>
        {
            long flag = ((Instance)a[1].Ref!).Fields[0].Bits;
            return Value.From(
                (((Instance)a[0].Ref!).Fields[0].Bits & flag) == flag);
        });
    }

    // Parametr Equals(object) albo Equals(T).
    static object? Boxed(ModMethod method, Value value) =>
        method.Parameters[0].Kind == Kind.Ref
            ? value.Ref
            : new Instance(method.Owner, [value]);

    static int Compare(Kind kind, Value a, Value b) => kind switch
    {
        Kind.Double => a.Double.CompareTo(b.Double),
        Kind.Float  => a.Single.CompareTo(b.Single),
        Kind.ULong  => ((ulong)a.Bits).CompareTo((ulong)b.Bits),
        Kind.UInt   => ((uint)a.Bits).CompareTo((uint)b.Bits),
        _           => a.Bits.CompareTo(b.Bits),
    };

    static IEnumerable<(string Name, Native Native)> Objects()
    {
        const string O = "System.Object::";
        Native nothing = (_, _, _) => default;
        yield return ($"{O}.ctor/0", nothing);
        yield return ($"{O}ToString/0", (machine, _, a) => Value.From(
            a[0].Ref is string || a[0].Ref is Instance { Type:
                { IsValue: true, Kind: not Kind.Struct } }
                ? machine.Text(a[0].Ref)
                : machine.TypeOf(a[0].Ref!).ToString()));
        yield return ($"{O}Equals/1", (machine, _, a) =>
            Value.From(machine.AreEqual(a[0].Ref, a[1].Ref)));
        yield return ($"{O}GetHashCode/0", (machine, _, a) =>
            Value.From(machine.HashOf(a[0].Ref)));
        yield return ($"{O}ReferenceEquals/2", (_, _, a) =>
            Value.From(ReferenceEquals(a[0].Ref, a[1].Ref)));
        yield return ("System.Array::Empty/0", (machine, method, _) =>
            Value.From(machine.NewArray(method.Result, 0)));
        yield return ("System.Array::get_Length/0", (_, _, a) =>
            Value.From(((ArrayInstance)a[0].Ref!).Items.Length));

        yield return ("System.Delegate::Combine/2", (machine, _, a) =>
        {
            if (a[0].Ref is not DelegateInstance first) return a[1];
            if (a[1].Ref is not DelegateInstance second) return a[0];
            machine.Charge(2 * (first.Calls.Length + second.Calls.Length));
            return Value.From(new DelegateInstance(
                first.Type, [.. first.Calls, .. second.Calls]));
        });
        yield return ("System.Delegate::Remove/2", (_, _, a) =>
            Value.From(Without(
                (DelegateInstance?)a[0].Ref, (DelegateInstance?)a[1].Ref)));
        // Dodawanie do "event": w modzie działa tylko jeden wątek.
        yield return ("System.Threading.Interlocked::CompareExchange/3",
            (_, _, a) =>
            {
                Value before = a[0].Target;
                if (before.Ref == a[2].Ref && before.Bits == a[2].Bits)
                    a[0].Target = a[1];
                return before;
            });
        yield return ("System.Environment::get_CurrentManagedThreadId/0",
            (_, _, _) => Value.From(1));
        yield return ($"{O}GetType/0", (machine, _, a) =>
            Value.From(machine.TypeOf(a[0].Ref!)));
        yield return ("System.Type::GetTypeFromHandle/1", (_, _, a) => a[0]);
        yield return ("System.Type::op_Equality/2", (_, _, a) =>
            Value.From(ReferenceEquals(a[0].Ref, a[1].Ref)));
        yield return ("System.Type::op_Inequality/2", (_, _, a) =>
            Value.From(!ReferenceEquals(a[0].Ref, a[1].Ref)));
        yield return ("System.Type::get_Name/0", (_, _, a) =>
            Value.From(ShortName((ModType)a[0].Ref!)));
        yield return ("System.Type::ToString/0", (_, _, a) =>
            Value.From(a[0].Ref!.ToString()));
    }

    static string ShortName(ModType type) =>
        type.Name[(type.Name.LastIndexOfAny(['.', '+']) + 1)..];

    // To, co kompilator C# woła za plecami autora moda.
    static IEnumerable<(string Name, Native Native)> Helpers()
    {
        const string R = "System.Runtime.CompilerServices.RuntimeHelpers::";
        yield return ($"{R}InitializeArray/2", FillArray);
        yield return ($"{R}EnsureSufficientExecutionStack/0",
            (_, _, _) => default);
        yield return ($"{CompilerHelpers}::InlineArrayElementRef/2",
            (_, _, a) => Value.Address(InlineItems(a[0]), a[1].Int));
        yield return ($"{CompilerHelpers}::InlineArrayElementRefReadOnly/2",
            (_, _, a) => Value.Address(InlineItems(a[0]), a[1].Int));
        yield return ($"{CompilerHelpers}::InlineArrayFirstElementRef/1",
            (_, _, a) => Value.Address(InlineItems(a[0]), 0));
        yield return ($"{CompilerHelpers}::InlineArrayAsReadOnlySpan/2",
            InlineSpan);
        yield return ($"{CompilerHelpers}::InlineArrayAsSpan/2", InlineSpan);
    }

    static Value[] InlineItems(Value address) =>
        ((Instance)address.Target.Ref!).Fields;

    // Span dzieli miejsca ze strukturą, więc zapis przez niego ją zmienia.
    static Value InlineSpan(Machine machine, ModMethod method, Span<Value> a)
    {
        ModType items = machine.Program.ArrayOf(method.Result.Arguments[0]);
        return Value.From(new Instance(method.Result,
        [
            Value.From(new ArrayInstance(items, InlineItems(a[0]))),
            Value.From(0),
            a[1],
        ]));
    }

    static DelegateInstance? Without(
        DelegateInstance? from, DelegateInstance? removed)
    {
        if (from == null || removed == null) return from;
        int start = from.Calls.AsSpan().LastIndexOf(removed.Calls);
        if (start < 0) return from;
        (object?, ModMethod)[] left =
        [
            .. from.Calls[..start],
            .. from.Calls[(start + removed.Calls.Length)..],
        ];
        return left.Length == 0 ? null : new(from.Type, left);
    }

    static Value FillArray(Machine machine, ModMethod method, Span<Value> a)
    {
        var array = (ArrayInstance)a[0].Ref!;
        var field = (ModField)a[1].Ref!;
        BlobReader data = field.Owner.Module!.Data(field);
        Kind kind = array.Type.Element!.Kind;
        for (int i = 0; i < array.Items.Length; i++)
            array.Items[i] = kind switch
            {
                Kind.Bool or Kind.Byte   => Value.From((int)data.ReadByte()),
                Kind.SByte               => Value.From((int)data.ReadSByte()),
                Kind.Short               => Value.From((int)data.ReadInt16()),
                Kind.UShort or Kind.Char =>
                    Value.From((int)data.ReadUInt16()),
                Kind.Int or Kind.UInt    => Value.From(data.ReadInt32()),
                Kind.Float               => Value.From(data.ReadSingle()),
                Kind.Double              => Value.From(data.ReadDouble()),
                _                        => Value.From(data.ReadInt64()),
            };
        return default;
    }
}
