using System.Numerics;

namespace Kosmos.Interface;

/// <summary>Prostokąt na ekranie, od lewego górnego rogu.</summary>
readonly record struct Area(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Vector2 Center => new(X + Width / 2, Y + Height / 2);

    public bool Contains(Vector2 point) =>
        point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;

    /// <summary>Czy prostokąty się nakładają.</summary>
    public bool Meets(Area other) =>
        X < other.Right && other.X < Right
        && Y < other.Bottom && other.Y < Bottom;

    /// <summary>Koło o podanym środku, wpisane w kwadrat.</summary>
    public static Area Around(Vector2 center, float radius) => new(
        center.X - radius, center.Y - radius, 2 * radius, 2 * radius);

    /// <summary>
    /// Kawałek o wysokości height, odcięty od góry; reszta trafia do rest.
    /// </summary>
    public Area Top(float height, out Area rest)
    {
        // Kolejność jest ważna: rest bywa tą samą zmienną co this.
        Area top = this with { Height = height };
        rest = new(X, Y + height, Width, Height - height);
        return top;
    }

    /// <summary>Prostokąt mniejszy o margines z każdej strony.</summary>
    public Area Inset(float margin) => new(
        X + margin, Y + margin, Width - 2 * margin, Height - 2 * margin);
}
