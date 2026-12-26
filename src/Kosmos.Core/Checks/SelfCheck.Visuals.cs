using System.Numerics;
using System.Runtime.CompilerServices;
using Kosmos.Interface;
using Kosmos.Rendering;

namespace Kosmos;

// Ta część obrazu, którą liczy procesor: płomień, dym i rozdzielczość.
public static partial class SelfCheck
{
    static void CheckVisuals(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn("iskra", IndexOf(world.System, "Nova"));
        CheckSky(craft);
        CheckPlume(craft);
        CheckSmoke(world, craft);
        CheckResolution();
        CheckFont(core);
        CheckLayout();
        Check(
            "opis ciała ma rozmiar, jakiego wymaga shader",
            Unsafe.SizeOf<SceneData.BodyData>() % 16 == 0,
            $"{Unsafe.SizeOf<SceneData.BodyData>()} B");
    }

    static void CheckLayout()
    {
        string path = Path.Combine(
            Path.GetTempPath(), Path.GetRandomFileName(), "uklad.json");
        var moved = new Spot(-120.5f, 40, 1.25f);
        var layout = new Layout(path);
        layout["Kula"] = moved;
        bool kept = layout.Save() && new Layout(path)["Kula"] == moved;
        File.WriteAllText(path, "{ \"Kula\": ");
        bool broken = new Layout(path)["Kula"] == Spot.Home;
        Directory.Delete(Path.GetDirectoryName(path)!, true);

        var home = new Area(500, 600, 200, 100);
        Area corner = new Spot(1e9f, -1e9f, 50).Fitted(home, 1200, 700)
            .Of(home);
        bool visible = corner == new Area(800, 0, 400, 200);
        bool still = Spot.Home.Fitted(home, 1200, 700) == Spot.Home;
        Check(
            "układ przyrządów wraca z pliku i mieści się na ekranie",
            kept && broken && visible && still,
            $"zapis {kept}, zepsuty plik {broken}, brzeg {corner}");
    }

    static void CheckFont(Content core)
    {
        const string alphabet = "aąbcćdeęfghijklłmnńoóprsśtuwyzźż0123456789";
        Gui.Start(Typeface.All.Select(face => face.Read()));
        string letters = string.Concat(core.Bodies.Values
            .SelectMany(body => body.LaunchSites
                .Select(site => site.Name).Append(body.Name))
            .Concat(core.Rockets.Values.Select(rocket => rocket.Name))
            .Append(alphabet)
            .Append(alphabet.ToUpperInvariant())
            .Append("−×°≈→…•²³"));
        for (int number = 0; number < Typeface.All.Length; number++)
        {
            Gui.UseFont(number);
            string unknown = string.Concat(
                letters.Where(letter => !Gui.Knows(letter)).Distinct());
            Check(
                $"{Typeface.All[number].Name} zna wszystkie litery",
                unknown == "", $"brakujące: \"{unknown}\"");
        }
        CheckButton();
        Gui.Stop();
    }

    // ImGui bez karty: przycisk ma zareagować na wciśnięcie i puszczenie,
    // a napis zamienić się w trójkąty i litery w atlasie.
    static void CheckButton()
    {
        var area = new Area(100, 100, 80, 30);
        var vertices = new byte[4096 * Gui.VertexSize];
        var indices = new ushort[8192];
        var commands = new GuiCommand[16];
        var atlas = new byte[Gui.AtlasSide * Gui.AtlasSide];
        int drawn = 0;
        bool Frame(bool pressed, bool released)
        {
            Gui.Frame(
                new(800, 600), 0.02f, new(120, 110, pressed, released), 0,
                EditKeys.None, "");
            Gui.Text("Start", new(110, 105), 16, Palette.Light);
            bool clicked = Gui.Button(1, area).Clicked;
            drawn = Gui.Draw(vertices, indices, commands, atlas);
            return clicked;
        }
        bool early = Frame(false, false) | Frame(true, false);
        bool clicked = Frame(false, true) | Frame(false, false);
        int inked = atlas.Count(pixel => pixel > 0);
        Check(
            "ImGui rysuje napisy i zauważa kliknięcie",
            !early && clicked && drawn > 0 && inked > 200,
            $"poleceń {drawn}, zapisanych pikseli atlasu {inked}");
    }

    static void CheckSky(Craft craft)
    {
        Vector4[] table = SkyLight.Of(craft.Body).Table;
        // Pierwszy wiersz nieba leży przy gruncie: od nocy do zenitu.
        Vector4 night = table[SkyLight.Suns * SkyLight.Heights];
        Vector4 noon = table[SkyLight.Suns * (SkyLight.Heights + 1) - 1];
        Check(
            "niebo jest w dzień niebieskie, a w nocy ciemne",
            table.All(light => light.X >= 0 && light.Y >= 0 && light.Z >= 0)
                && noon.Z > 1.5f * noon.X && night.Z < 0.02f * noon.Z,
            $"południe {noon.X:F3} {noon.Y:F3} {noon.Z:F3}, "
                + $"noc {night.Z:F5}");
    }

    static void CheckPlume(Craft craft)
    {
        Plume At(double altitude) => Plume.From(
            FlameKind.Kerosene, 0.5, 1, craft.Body, altitude);
        Plume low = At(0), high = At(100_000);
        Check(
            "płomień rozszerza się w próżni",
            high.Radius > 3 * low.Radius
                && low.Shock > 0.2 && high.Shock < 0.01,
            $"promień {low.Radius:F2} m przy gruncie, "
            + $"{high.Radius:F2} m w próżni; fale uderzeniowe "
            + $"{low.Shock * 100:F0}% i {high.Shock * 100:F0}%");
    }

    // Po zapłonie dym ma otoczyć rakietę bez przerw i leżeć nisko, a potem nie
    // przekroczyć miejsca w buforze karty.
    static void CheckSmoke(World world, Craft craft)
    {
        var fire = new Flames.Fire(0.5f, 20, default, 1);
        const int ignition = 100, climb = 3000;     // takty
        Vector3D pad = craft.Position;
        BodyAxes axes = BodyAxes.Fixed;
        var smoke = new SmokeTrail();
        void Burn(int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                Fly(world, craft, default, 1);
                smoke.Update(
                    craft, craft.Position, axes, fire, world.Time);
            }
        }

        Burn(ignition);
        Vector4[] cloud = smoke.Describe(pad, axes)
            .Slice(SmokeTrail.Groups, SmokeTrail.PadSize).ToArray();
        float farthest = cloud[1].W;
        float highest = cloud.Skip(4).Max(ring => ring.X + ring.Y);
        bool closed = cloud.Skip(4).All(ring => ring.X > 0)
            && cloud[0].W < 0.2f * farthest;

        Burn(climb);
        Check(
            "dym rozlewa się po gruncie",
            closed && farthest > 2 * highest
                && smoke.Count <= SmokeTrail.MaxNodes,
            $"po 2 s sięga {farthest:F0} m na boki i {highest:F0} m "
            + $"w górę; po minucie węzłów {smoke.Count}");
    }

    static void CheckResolution()
    {
        ResolutionControl fast = Settle(fullFrame: 3);
        ResolutionControl slow = Settle(fullFrame: 100);
        Check(
            "rozdzielczość dopasowuje się do karty",
            fast.Scale > 1.5f && slow.Milliseconds is > 10 and < 30,
            $"szybka {fast.Scale * 100:F0}%, wolna {slow.Scale * 100:F0}% "
            + $"i {slow.Milliseconds:F0} ms na klatkę");
    }

    // Udaje kartę, na której pełny obraz trwa fullFrame ms.
    static ResolutionControl Settle(float fullFrame)
    {
        var control = new ResolutionControl();
        for (int frame = 0; frame < 600; frame++)
            control.Measure(fullFrame * control.Scale * control.Scale);
        return control;
    }

    // Kto krąży po kole w pierścieniu, ma stać wśród skał, a skała ma być
    // ta sama, z którego rzędu by na nią patrzeć.
    static void CheckRingSpot()
    {
        const double mu = 3.79e16, radius = 1.0572e8 + 70;
        var pole = new Vector3D(0.3, -0.2, 0.9).Unit;
        Vector3D outward = Vector3D.Cross(pole, new(0, 1, 0)).Unit;
        Vector3D forward = Vector3D.Cross(pole, outward);
        double pace = Math.Sqrt(mu / radius) / radius;
        RingSpot At(double time, double farther = 0) => RingSpot.At(
            (outward * Math.Cos(pace * time)
                + forward * Math.Sin(pace * time)) * (radius + farther),
            pole, mu, time);

        double Apart(double one, double other) =>
            Math.Abs(Math.IEEERemainder(one - other, RingSpot.Period));
        const double late = 8e8;
        double slipped = Apart(At(late + 60).Along, At(late).Along);
        Check(
            "skały pierścienia krążą razem ze statkiem", slipped < 15,
            $"{slipped:F1} m w minutę");

        RingSpot here = At(late), next = At(late, RingSpot.Row);
        double gap = Apart(here.Along - here.Drift, next.Along);
        Check(
            "sąsiednie rzędy skał pasują do siebie",
            next.RowNumber == here.RowNumber + 1 && gap < 0.01,
            $"{gap:F4} m");
    }

    // Fizyka czyta kafle, a karta całe ściany: to ma być ten sam grunt.
    static unsafe void CheckMaps(Content core)
    {
        foreach (var (name, map) in core.Maps)
        {
            int size = map.Kind == MapKind.Height
                ? map.Size
                : map.SizeFor(SurfaceMap.BaseSize + 1);
            var texels = new byte[map.BytesFrom(size)];
            fixed (byte* first = texels) map.Read(size, (nint)first);
            if (map.Kind != MapKind.Height)
            {
                Check($"mapa {name}", true, $"{size} punktów");
                continue;
            }
            int place = size * size + size / 3 * size + size / 5;
            double drawn = map.Low + map.Range
                * BitConverter.ToUInt16(texels, 2 * place) / ushort.MaxValue;
            double stood = map.HeightAt(CubeSides.FromCube(
                1,
                (size / 5 * 2 + 1.0) / size - 1,
                (size / 3 * 2 + 1.0) / size - 1));
            Check(
                $"mapa {name}", Math.Abs(drawn - stood) < 0.05,
                $"karta {drawn:F1} m, fizyka {stood:F1} m");
        }
    }
}
