using System.Numerics;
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
        CheckPlume(craft);
        CheckSmoke(world, craft);
        CheckResolution();
        CheckFont(core);
    }

    static void CheckFont(Content core)
    {
        const string alphabet = "aąbcćdeęfghijklłmnńoóprsśtuwyzźż0123456789";
        string unknown = string.Concat(core.Bodies.Values
            .SelectMany(body => body.LaunchSites
                .Select(site => site.Name).Append(body.Name))
            .Concat(core.Rockets.Values.Select(rocket => rocket.Name))
            .Append(alphabet)
            .Append(alphabet.ToUpperInvariant())
            .SelectMany(name => name)
            .Where(letter => !Typeface.Knows(letter))
            .Distinct());
        int strokes = Typeface.Lines.Length;
        Check(
            "font zna wszystkie litery w nazwach",
            unknown == "" && strokes <= Renderer.MaxStrokes,
            $"brakujące: \"{unknown}\", odcinków {strokes}");
    }

    static void CheckPlume(Craft craft)
    {
        Plume low = Plume.From(craft.Rocket, craft.Body, 0);
        Plume high = Plume.From(craft.Rocket, craft.Body, 100_000);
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
        const double nozzleRadius = 0.5;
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
                    craft, craft.Position, axes, nozzleRadius, world.Time);
            }
        }

        Burn(ignition);
        Vector4[] cloud = smoke.Describe(pad, axes)
            .Slice(SmokeTrail.Groups, SmokeTrail.PadSize).ToArray();
        float farthest = cloud[1].W;
        float highest = cloud.Skip(2).Max(ring => ring.X + ring.Y);
        bool closed = cloud.Skip(2).All(ring => ring.X > 0)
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
}
