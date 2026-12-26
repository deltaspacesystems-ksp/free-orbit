using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>To, co widzi kamera w jednej klatce.</summary>
/// <param name="Position">Położenie w świecie, m.</param>
/// <param name="FromRocket">Położenie względem podstawy rakiety, m.</param>
/// <param name="Right">Kierunek w prawo na ekranie.</param>
/// <param name="Up">Kierunek w górę ekranu.</param>
/// <param name="TanX">Tangens połowy kąta widzenia w poziomie.</param>
/// <param name="TanY">Tangens połowy kąta widzenia w pionie.</param>
readonly record struct View(
    Vector3D Position,
    Vector3D FromRocket,
    Vector3D Right,
    Vector3D Up,
    float TanX,
    float TanY)
{
    /// <summary>Kierunek patrzenia.</summary>
    public Vector3D Forward => Cross(Up, Right);

    /// <summary>
    /// Ten sam widok z kamerą odsuniętą w bok o tyle metrów.
    /// </summary>
    public View Aside(double meters) => this with
    {
        Position   = Position + Right * meters,
        FromRocket = FromRocket + Right * meters,
    };

    /// <summary>
    /// Miejsce na ekranie dla punktu podanego względem kamery: 0..1 od lewej
    /// i od góry, albo null, gdy punkt jest poza ekranem.
    /// </summary>
    public Vector2? Project(Vector3D relative)
    {
        double depth = Dot(relative, Forward);
        if (depth <= 0) return null;
        double x = Dot(relative, Right) / depth / TanX;
        double y = Dot(relative, Up) / depth / TanY;
        if (Math.Abs(x) > 1 || Math.Abs(y) > 1) return null;
        return new((float)(x + 1) / 2, (float)(1 - y) / 2);
    }
}

/// <summary>Kamera krążąca wokół wybranego punktu.</summary>
/// <param name="yaw">Obrót na początku; 0 patrzy na północ, rad.</param>
/// <param name="pitch">Wzniesienie na początku, rad.</param>
sealed class Camera(float yaw, float pitch)
{
    const float DragSpeed = 0.005f;         // radiany na piksel
    const float ZoomSpeed = 0.15f;
    const float MaxPitch = 1.5f;            // tuż przed zenitem
    const float GlideSpeed = 6;              // 1/s
    const double AboveGround = 1.5;         // m

    // Środek obrazu w długościach rakiety od jej podstawy: nisko, żeby
    // płomienia nie zasłaniały przyrządy u dołu ekranu.
    const double LowAim = 0.15;

    /// <summary>Środek obrazu, w długościach rakiety od podstawy.
    /// </summary>
    public double Aim { get; set; } = LowAim;

    /// <summary>
    /// Kąt widzenia w pionie, stopnie. Większy pokazuje więcej otoczenia
    /// i mocniej czuć prędkość.
    /// </summary>
    public float ViewAngle { get; set; } = 60;

    float goal;     // odległość, do której dojeżdża kamera; 0 = stoi

    float TanHalfView => MathF.Tan(float.DegreesToRadians(ViewAngle) / 2);

    /// <summary>
    /// Z jakiej odległości przedmiot o takiej wysokości zajmuje podaną część
    /// ekranu, m.
    /// </summary>
    public float DistanceFor(float height, float share) =>
        height / (2 * TanHalfView * share);

    /// <summary>Odległość od środka obrazu, m.</summary>
    public float Distance { get; set; } = 1;

    /// <summary>Płynnie zmienia odległość na podaną, m.</summary>
    public void GlideTo(float distance) => goal = distance;

    /// <summary>
    /// Jaką część pozostałej drogi płynny ruch pokonuje w tym czasie, 0..1.
    /// </summary>
    public static float GlidePart(float seconds) =>
        1 - MathF.Exp(-GlideSpeed * seconds);

    /// <summary>Obraca i przybliża kamerę według ruchów gracza.</summary>
    /// <param name="controls">Ruchy myszy albo palców.</param>
    /// <param name="nearest">Najmniejsza odległość, m.</param>
    /// <param name="farthest">Największa odległość, m.</param>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    public void Move(
        in Controls controls, float nearest, float farthest, float seconds)
    {
        // Kółko przerywa dojazd do nowego miejsca.
        if (controls.Zoom != 0) goal = 0;
        if (goal > 0)
        {
            Distance *= MathF.Pow(goal / Distance, GlidePart(seconds));
            if (MathF.Abs(goal / Distance - 1) < 0.002f) goal = 0;
        }
        yaw += controls.DragX * DragSpeed;
        pitch = Math.Clamp(
            pitch + controls.DragY * DragSpeed, -MaxPitch, MaxPitch);
        Distance = Math.Clamp(
            Distance * MathF.Exp(-controls.Zoom * ZoomSpeed),
            nearest,
            farthest);
    }

    /// <summary>Ustawia kamerę w wybranym miejscu.</summary>
    /// <param name="around">Obrót; 0 patrzy na północ, rad.</param>
    /// <param name="above">Wzniesienie, rad.</param>
    /// <param name="distance">Odległość, m.</param>
    public void Stand(float around, float above, float distance)
    {
        yaw = around;
        pitch = Math.Clamp(above, -MaxPitch, MaxPitch);
        (Distance, goal) = (distance, 0);
    }

    /// <summary>Powoli krąży, na przykład za menu.</summary>
    /// <param name="angle">O ile radianów się obrócić.</param>
    public void Drift(float angle) => yaw += angle;

    /// <summary>Widok na statek; góra to kierunek od środka ciała.</summary>
    /// <param name="craft">Statek w środku obrazu.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="aspect">Szerokość ekranu przez wysokość.</param>
    public View LookAt(Craft craft, InterpolatedState state, float aspect)
    {
        Vector3D bodyCenter = state.Positions[craft.Reference];
        Vector3D rocket = state.Positions[craft.Slot] - bodyCenter;
        Vector3D nose =
            From(Vector3.Transform(Vector3.UnitY, state.RotationOf(craft)));
        Vector3D middle =
            rocket + nose * (craft.Rocket.Look.Length * Aim);

        Vector3D up = rocket.Unit;
        Vector3D eye = middle + Away(up, craft.Body.EastAt(up)) * Distance;
        eye = AvoidGround(
            eye, craft.Body, craft.Body.AxesAt(state.Time));
        return Look(bodyCenter, eye, middle, up, rocket, aspect);
    }

    /// <summary>
    /// Widok na dowolny punkt układu; góra to północ orbit.
    /// </summary>
    /// <param name="center">Środek obrazu w świecie, m.</param>
    /// <param name="rocket">Podstawa rakiety w świecie, m.</param>
    /// <param name="aspect">Szerokość ekranu przez wysokość.</param>
    public View LookAt(Vector3D center, Vector3D rocket, float aspect)
    {
        Vector3D up = -BodyAxes.Fixed.South;
        Vector3D eye = Away(up, BodyAxes.Fixed.East) * Distance;
        return Look(
            center, eye, default, up, rocket - center, aspect);
    }

    // Wszystko oprócz origin podane względem origin, dla dokładności.
    View Look(
        Vector3D origin,
        Vector3D eye,
        Vector3D target,
        Vector3D up,
        Vector3D rocket,
        float aspect)
    {
        Vector3D forward = (target - eye).Unit;
        Vector3D right = Cross(forward, up).Unit;
        return new(
            origin + eye,
            eye - rocket,
            right,
            Cross(right, forward),
            TanHalfView * aspect,
            TanHalfView);
    }

    // Kierunek od środka obrazu do kamery.
    Vector3D Away(Vector3D up, Vector3D east)
    {
        // Nad samym biegunem wschodu nie ma, więc każdy kierunek jest dobry.
        if (east == default) east = new(1, 0, 0);
        Vector3D north = Cross(up, east);
        Vector3D back = north * -Math.Cos(yaw) + east * -Math.Sin(yaw);
        return back * Math.Cos(pitch) + up * Math.Sin(pitch);
    }

    static Vector3D AvoidGround(Vector3D eye, Body body, in BodyAxes axes)
    {
        double lowest = body.Radius + AboveGround
            + body.GroundAt(axes.ToLocal(eye));
        return eye.Length < lowest ? eye.Unit * lowest : eye;
    }
}
