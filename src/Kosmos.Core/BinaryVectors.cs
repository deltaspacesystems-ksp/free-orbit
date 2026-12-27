using System.Numerics;

namespace Kosmos;

/// <summary>
/// Liczby i wektory w zapisie gry i w sieci, bez nagłówków. Odczyt odrzuca
/// nieskończoności i NaN, bo zepsułyby cały świat.
/// </summary>
static class BinaryVectors
{
    public static void Write(this BinaryWriter writer, Vector3 v)
    {
        writer.Write(v.X);
        writer.Write(v.Y);
        writer.Write(v.Z);
    }

    public static void Write(this BinaryWriter writer, Vector3D v)
    {
        writer.Write(v.X);
        writer.Write(v.Y);
        writer.Write(v.Z);
    }

    public static void Write(this BinaryWriter writer, Quaternion q)
    {
        writer.Write(q.X);
        writer.Write(q.Y);
        writer.Write(q.Z);
        writer.Write(q.W);
    }

    public static double ReadFinite(this BinaryReader reader) =>
        Finite(reader.ReadDouble());

    public static Vector3 ReadVector3(this BinaryReader reader) => new(
        Finite(reader.ReadSingle()),
        Finite(reader.ReadSingle()),
        Finite(reader.ReadSingle()));

    public static Vector3D ReadVector3D(this BinaryReader reader) =>
        new(reader.ReadFinite(), reader.ReadFinite(), reader.ReadFinite());

    public static Quaternion ReadQuaternion(this BinaryReader reader)
    {
        var turn = new Quaternion(
            reader.ReadVector3(), Finite(reader.ReadSingle()));
        return Math.Abs(turn.LengthSquared() - 1) < 0.01
            ? turn
            : throw new InvalidDataException("this is not a rotation");
    }

    static T Finite<T>(T value) where T : IFloatingPoint<T> =>
        T.IsFinite(value)
            ? value
            : throw new InvalidDataException("this is not a number");
}
