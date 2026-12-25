using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos.Interface;

/// <summary>
/// Sztuczny horyzont: kula z szarym niebem, czarnym gruntem i znakami
/// kierunków, widziana przez nos rakiety. Góra kuli to brzuch statku (+Z).
/// </summary>
sealed class NavigationBall(Ui ui)
{
    const float IconSize = 13, LetterSize = 7.5f;

    // O tyle stopni nad horyzontem stoją litery.
    const double LetterPitch = 9;

    static readonly (string Letter, double Angle)[] Compass =
        [("N", 0), ("E", 90), ("S", 180), ("W", 270)];

    // Kierunki świata w miejscu, nad którym jest statek.
    readonly record struct Place(Vector3D East, Vector3D North, Vector3D Up)
    {
        public Vector3D ToLocal(Vector3D v) =>
            new(Dot(v, East), Dot(v, North), Dot(v, Up));
    }

    /// <summary>Rysuje kulę.</summary>
    /// <param name="flight">Lot.</param>
    /// <param name="center">Środek kuli.</param>
    /// <param name="radius">Promień kuli.</param>
    /// <returns>Kurs i pochylenie nosa do pokazania obok.</returns>
    public (string Course, string Pitch) Draw(
        in Flight flight, Vector2 center, float radius)
    {
        Craft craft = flight.Craft;
        Quaternion rotation = flight.Rotation;
        Place place = PlaceOf(craft);
        Vector3D Seen(Vector3D axis) =>
            place.ToLocal(Turning.Rotate(rotation, axis).Unit);
        Vector3D nose = Seen(new(0, 1, 0));

        ui.Ball(
            center, radius,
            Turning.FromAxes(
                Seen(new(1, 0, 0)), nose, Seen(new(0, 0, 1))));

        void Mark(string sign, Vector3D direction, Vector4 color, float size)
        {
            Vector3D ship = Turning.RotateBack(rotation, direction.Unit);
            if (ship.Y < 0.1) return;
            ui.Text(
                sign,
                center.X + (float)ship.X * radius * 0.94f,
                center.Y - (float)ship.Z * radius * 0.94f - size / 2,
                size, color, Align.Center);
        }

        foreach (var (letter, angle) in Compass)
        {
            double heading = double.DegreesToRadians(angle);
            double rise = double.DegreesToRadians(LetterPitch);
            Mark(
                letter,
                (place.North * Math.Cos(heading)
                    + place.East * Math.Sin(heading)) * Math.Cos(rise)
                    + place.Up * Math.Sin(rise),
                Palette.Light, LetterSize);
        }
        Mark($"{Typeface.Vertical}", place.Up, Palette.Muted, IconSize);
        if (craft.Heading.Length > 1)
        {
            Mark(
                $"{Typeface.Prograde}", craft.Heading,
                Palette.Light, IconSize);
            Mark(
                $"{Typeface.Retrograde}", -craft.Heading,
                Palette.Light, IconSize);
        }
        ui.Text(
            $"{Typeface.Nose}", center.X, center.Y - 8, 16,
            Palette.Signal, Align.Center);
        return DescribeNose(nose);
    }

    static Place PlaceOf(Craft craft)
    {
        Vector3D up = craft.Position.Unit;
        Vector3D east = craft.Body.EastAt(up);
        if (east == default) east = new(1, 0, 0);
        return new(east, Cross(up, east), up);
    }

    static (string Course, string Pitch) DescribeNose(Vector3D nose)
    {
        double pitch =
            double.RadiansToDegrees(Math.Asin(Math.Clamp(nose.Z, -1, 1)));
        double heading =
            double.RadiansToDegrees(Math.Atan2(nose.X, nose.Y));
        // Prosto w górę kurs nic nie znaczy.
        string course = Math.Abs(pitch) > 89
            ? "--"
            : $"{(heading + 360) % 360:000}°";
        return (course, $"{pitch:+0;-0;0}°");
    }
}
