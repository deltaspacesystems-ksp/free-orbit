namespace FreeOrbit;

// Ten plik jest też w Kosmos.Core, bo obie strony muszą znać te numery.

enum WorldNumber
{
    Time,
    Step,
    Warp,
    Ticks,
}

enum ShipNumber
{
    Fuel,
    MaxFuel,
    Mass,
    Altitude,
    Height,
    SkinTemperature,
    HeatLimit,
    Load,
    Mach,
    AirDensity,
    DynamicPressure,
    DeltaV,
    Throttle,
    Hold,
    Body,
    Landed,
    Crashed,
    Burning,
    InOrbit,
    Apoapsis,
    Periapsis,
    Charge,
    MaxCharge,
    Volts,
    Amps,
    PowerMade,
    PowerUsed,
    Powered,
}

enum ShipVector
{
    Position,
    Velocity,
    SurfaceVelocity,
    AirVelocity,
    Nose,
    Steer,
}

enum BodyNumber
{
    Radius,
    SurfaceGravity,
    AtmosphereTop,
    PositionX,
    PositionY,
    PositionZ,
}
