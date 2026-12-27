using Inline = System.Runtime.CompilerServices.InlineArrayAttribute;

#pragma warning disable CS9113
#pragma warning disable CS0169, CS0649, CS9181, CS9184, IDE0044, IDE0051

namespace Bcl.Text
{
    public class StringBuilder(string text)
    {
        string text = text;

        public StringBuilder() : this("") { }
        public StringBuilder(int capacity) : this("") { }

        public int Length => text.Length;

        public StringBuilder Append(string? part)
        {
            text += part;
            return this;
        }

        public StringBuilder Append(char part) => Append(part.ToString());
        public StringBuilder Append(int part) => Append(part.ToString());
        public StringBuilder Append(long part) => Append(part.ToString());
        public StringBuilder Append(double part) => Append(part.ToString());
        public StringBuilder Append(bool part) => Append(part.ToString());
        public StringBuilder Append(object? part) => Append(part?.ToString());
        public StringBuilder AppendLine() => Append("\n");
        public StringBuilder AppendLine(string? part) =>
            Append(part).Append("\n");

        public StringBuilder Append(
            ref Runtime.CompilerServices.DefaultInterpolatedStringHandler part)
            => Append(part.ToStringAndClear());

        public StringBuilder Clear()
        {
            text = "";
            return this;
        }

        public override string ToString() => text;
    }
}

namespace Bcl.Runtime.CompilerServices
{
    // Tak kompilator zapisuje teksty z klamrami: $"{x:F1} km".
    public struct DefaultInterpolatedStringHandler(int literals, int holes)
    {
        string text = "";

        public void AppendLiteral(string part) => text += part;
        public void AppendFormatted(string? part) => text += part;
        public void AppendFormatted<T>(T part) => text += part?.ToString();

        public void AppendFormatted<T>(T part, string? format) =>
            text += string.Format("{0:" + format + "}", part);

        public void AppendFormatted<T>(T part, int width) =>
            text += string.Format("{0," + width.ToString() + "}", part);

        public void AppendFormatted<T>(T part, int width, string? format) =>
            text += string.Format(
                "{0," + width.ToString() + ":" + format + "}", part);

        public void AppendFormatted(
            string? part, int width = 0, string? format = null) =>
            AppendFormatted<string?>(part, width);

        public string ToStringAndClear() => text;
        public override readonly string ToString() => text;
    }
}

namespace Bcl.Runtime.CompilerServices
{
    public static class RuntimeHelpers
    {
        // Wycinek tablicy: numbers[1..3].
        public static T[] GetSubArray<T>(T[] array, Range range)
        {
            int start = range.Start.GetOffset(array.Length);
            int count = range.End.GetOffset(array.Length) - start;
            return new Span<T>(array).Slice(start, count).ToArray();
        }
    }

    public class SwitchExpressionException(object? value)
        : InvalidOperationException($"switch does not handle: {value}")
    {
        public SwitchExpressionException() : this(null) { }
    }

    // W nich kompilator podaje kilka parametrów naraz ("params"). Ile razy
    // powtórzyć pole, interpreter czyta z atrybutu.
    [Inline(2)]
    public struct InlineArray2<T>
    {
        T first;
    }
    [Inline(3)]
    public struct InlineArray3<T>
    {
        T first;
    }
    [Inline(4)]
    public struct InlineArray4<T>
    {
        T first;
    }
    [Inline(5)]
    public struct InlineArray5<T>
    {
        T first;
    }
    [Inline(6)]
    public struct InlineArray6<T>
    {
        T first;
    }
    [Inline(7)]
    public struct InlineArray7<T>
    {
        T first;
    }
    [Inline(8)]
    public struct InlineArray8<T>
    {
        T first;
    }
    [Inline(9)]
    public struct InlineArray9<T>
    {
        T first;
    }
    [Inline(10)]
    public struct InlineArray10<T>
    {
        T first;
    }
    [Inline(11)]
    public struct InlineArray11<T>
    {
        T first;
    }
    [Inline(12)]
    public struct InlineArray12<T>
    {
        T first;
    }
    [Inline(13)]
    public struct InlineArray13<T>
    {
        T first;
    }
    [Inline(14)]
    public struct InlineArray14<T>
    {
        T first;
    }
    [Inline(15)]
    public struct InlineArray15<T>
    {
        T first;
    }
    [Inline(16)]
    public struct InlineArray16<T>
    {
        T first;
    }
}

namespace Bcl.Runtime.InteropServices
{
    // Kompilator wypełnia tak listy podane w nawiasach: [1, 2, 3].
    public static class CollectionsMarshal
    {
        public static void SetCount<T>(
            Collections.Generic.List<T> list, int count) =>
            list.SetCount(count);

        public static Span<T> AsSpan<T>(Collections.Generic.List<T> list) =>
            list.AsSpan();
    }
}
