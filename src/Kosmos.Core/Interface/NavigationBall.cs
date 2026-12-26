using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos.Interface;

/// <summary>
/// Sztuczny horyzont: kula z szarym niebem, czarnym gruntem i znakami
/// kierunków, widziana przez nos rakiety. Góra kuli to brzuch statku (+Z).
/// </summary>
sealed class NavigationBall(Ui ui)
{
    const float IconSize = 13, LetterSize = 7.5f, NumberSize = 5;

    // Przy brzegu kuli liczby wpadałyby na litery.
    const double NumberFacing = 0.6;

    // Znaki muszą być czytelne i na niebie, i na gruncie.
    const float MarkShadow = 0.8f;

    // O tyle stopni nad horyzontem stoją litery.
    const double LetterPitch = 9;

    static readonly (string Letter, double Angle)[] Compass =
        [("N", 0), ("E", 90), ("S", 180), ("W", 270)];

    static readonly double[] Pitches = [-60, -30, 30, 60];

    // Kierunki świata w miejscu, nad którym jest statek.
    readonly record struct Place(Vector3D East, Vector3D North, Vector3D Up)
    {
        // Kierunek o podanym kursie i wzniesieniu, w stopniach.
        public Vector3D Toward(double heading, double pitch)
        {
            var (sin, cos) = Math.SinCos(double.DegreesToRadians(heading));
            var (rise, flat) = Math.SinCos(double.DegreesToRadians(pitch));
            return (North * cos + East * sin) * flat + Up * rise;
        }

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

        // Facing: jak bardzo znak musi być zwrócony do nas, 0 brzeg kuli.
        void Mark(
            string sign,
            Vector3D direction,
            Vector4 color,
            float size,
            double facing = 0.1)
        {
            Vector3D ship = Turning.RotateBack(rotation, direction.Unit);
            if (ship.Y < facing) return;
            ui.Text(
                sign,
                center.X + (float)ship.X * radius * 0.94f,
                center.Y - (float)ship.Z * radius * 0.94f - size / 2,
                size, color, Align.Center, MarkShadow);
        }
        void Pair(
            char along, char against, Vector3D direction, Vector4 color)
        {
            Mark($"{along}", direction, color, IconSize);
            Mark($"{against}", -direction, color, IconSize);
        }

        foreach (var (letter, angle) in Compass)
        {
            Mark(
                letter, place.Toward(angle, LetterPitch), Palette.Light,
                LetterSize);
            foreach (double pitch in Pitches)
                Mark(
                    $"{Math.Abs(pitch)}", place.Toward(angle, pitch),
                    Palette.Light with { W = 0.7f }, NumberSize,
                    NumberFacing);
        }
        if (craft.NearGround)
        {
            Mark($"{Icons.Vertical}", place.Up, Palette.Muted, IconSize);
        }
        else
        {
            Vector3D normal = Cross(craft.Position, craft.Velocity);
            Pair(
                Icons.Normal, Icons.Antinormal, normal,
                Palette.Normal);
            Pair(
                Icons.RadialOut, Icons.RadialIn,
                Cross(craft.Velocity, normal), Palette.Radial);
        }
        if (craft.Heading.Length > 1)
            Pair(
                Icons.Prograde, Icons.Retrograde, craft.Heading,
                Palette.Motion);
        ui.Text(
            $"{Icons.Nose}", center.X, center.Y - 8, 16,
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
