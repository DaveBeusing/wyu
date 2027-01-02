using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal enum ProceduralFlightPhase { Ascent, Injection, Orbit, Brake, Descent, FinalApproach, Landed }

// Flight uses the reference recipe's actual radius and the same 60 Hz step as walking.
// A bounded controller tracks the powered legs. Orbit is an unpowered Verlet integration.
internal sealed class ProceduralFlight
{
    /// <summary>No flight takes as many steps. Over high mountains one takes about 36,100, elsewhere less than 30,000. A longer one
    /// does not end, and a save that tells of one is damaged.</summary>
    internal const int StepLimit = 45_000;
    private const double Dt = PlanetSurfaceWalker.StepSeconds;
    private const double MaximumThrust = PlanetFlight.MaximumThrust;
    private readonly double _mu;
    private readonly double _orbitRadius;
    private readonly double _angularSpeed;
    private readonly double _padRadius;
    private readonly PlanetVector _up;
    private readonly PlanetVector _east;
    private readonly PlanetVector _landingUp;
    private readonly double _landingRadius;
    private readonly double _landingAngle;
    private int _legTick;
    private double _angle, _orbitStart, _brakeStart, _brakeRadius;
    private int _brakeTicks;
    private PlanetVector _proposedThrust;

    // Climb and descent take 24 s, and longer to a high orbit, so that the thrust suffices.
    private readonly int _climbTicks;

    /// <param name="orbitMeters">See <see cref="ReferencePlanet.OrbitMeters"/>.</param>
    /// <param name="landing">Ends the flight above this place on the ground, on the shortest way from the pad after one full orbit.
    /// The heading then follows that way. Without it the craft returns to its pad.</param>
    internal ProceduralFlight(double radius, PlanetVector pad, PlanetVector heading, double orbitMeters, PlanetVector? landing = null)
    {
        _padRadius = Length(pad);
        _up = Unit(pad);
        var course = landing ?? heading;
        _east = Unit(Subtract(course, Scale(_up, Dot(_up, course))));
        _mu = PlanetSurfaceWalker.GravityStrength * radius * radius;
        _orbitRadius = radius + orbitMeters;
        _climbTicks = orbitMeters > 1000 ? 2400 : 1440;
        _angularSpeed = Math.Sqrt(_mu / _orbitRadius / _orbitRadius / _orbitRadius);
        (_landingUp, _landingRadius, _landingAngle) = (_up, _padRadius, 2 * Math.Tau);
        if (landing is { } place)
        {
            (_landingUp, _landingRadius, _landingAngle) = (Unit(place), Length(place), Math.Tau + Angle(place));
            // A full orbit at full speed ends ten seconds of flight past the pad, and braking starts ten seconds before the landing place.
            if (_landingAngle - Math.Tau < _angularSpeed * 21)
                throw new ArgumentOutOfRangeException(nameof(landing), "The landing place is too close to the pad.");
        }
        State = new PlanetFlightState(pad, default, PlanetFlightOrientation.Identity, Grounded: true);
    }

    internal PlanetFlightState State { get; private set; }
    internal ProceduralFlightPhase Phase { get; private set; }
    internal int Tick { get; private set; }
    internal bool CompletedOrbit { get; private set; }
    internal double OrbitDrift { get; private set; }
    /// <summary>Acceleration by the engines in the last accepted step. Zero while the craft coasts and after the touchdown.</summary>
    internal PlanetVector Thrust { get; private set; }
    /// <summary>Share of the full thrust in that step.</summary>
    internal float Throttle => (float)Math.Min(1, Length(Thrust) / MaximumThrust);
    internal double Height => Length(State.Position) - (Phase >= ProceduralFlightPhase.Descent ? _landingRadius : _padRadius);

    /// <summary>The place whose weather surrounds the craft. It moves from the pad to the landing place during the orbit.</summary>
    internal PlanetVector WeatherPlace
    {
        get
        {
            if (Phase < ProceduralFlightPhase.Orbit)
                return Scale(_up, _padRadius);
            if (Phase > ProceduralFlightPhase.Orbit)
                return Scale(_landingUp, _landingRadius);
            var part = Smooth(Math.Clamp((_angle - _orbitStart) / (_landingAngle - _angularSpeed * 10 - _orbitStart), 0, 1));
            return Circle(Mix(_padRadius, _landingRadius, part), part * Math.IEEERemainder(_landingAngle, Math.Tau));
        }
    }

    /// <summary>Direction of travel along the orbit, level at the craft. Above the pad it is the heading of the takeoff.</summary>
    internal PlanetVector Heading => Unit(Subtract(Scale(_east, Dot(State.Position, _up)), Scale(_up, Dot(State.Position, _east))));

    internal PlanetFlightState Propose()
    {
        var tick = _legTick + 1;
        return Phase switch
        {
            ProceduralFlightPhase.Ascent => Track(Scale(_up, Mix(_padRadius, _orbitRadius, Smooth(tick / (double)_climbTicks)))),
            ProceduralFlightPhase.Injection => Track(Circle(_orbitRadius, _angularSpeed * 20 * RampIntegral(tick / 1200d))),
            ProceduralFlightPhase.Orbit => Coast(),
            ProceduralFlightPhase.Brake => Track(Circle(Mix(_brakeRadius, _orbitRadius, Smooth(tick / (double)_brakeTicks)),
                Mix(_brakeStart, _landingAngle, 2 * (tick / (double)_brakeTicks - RampIntegral(tick / (double)_brakeTicks))))),
            ProceduralFlightPhase.Descent => Track(Scale(_landingUp, Mix(_orbitRadius, _landingRadius + 2.0, Smooth(tick / (double)_climbTicks)))),
            ProceduralFlightPhase.FinalApproach => Track(Add(State.Position, Scale(_landingUp, -0.45 * Dt))),
            _ => throw new InvalidOperationException("The craft has landed.")
        };
    }

    internal void Accept(PlanetFlightState next)
    {
        var previous = Angle(State.Position);
        var delta = Math.IEEERemainder(Angle(next.Position) - previous, Math.Tau);
        _angle += delta;
        State = next;
        Thrust = next.Grounded ? default : _proposedThrust;
        Tick++;
        _legTick++;
        switch (Phase)
        {
            case ProceduralFlightPhase.Ascent when _legTick == _climbTicks:
                Change(ProceduralFlightPhase.Injection);
                break;
            case ProceduralFlightPhase.Injection when _legTick == 1200:
                _orbitStart = _angle;
                Change(ProceduralFlightPhase.Orbit);
                break;
            case ProceduralFlightPhase.Orbit:
                OrbitDrift = Math.Max(OrbitDrift, Math.Abs(Length(next.Position) - _orbitRadius));
                if (OrbitDrift > 12)
                    throw new InvalidOperationException("Procedural orbit exceeded the 12 m radial envelope.");
                CompletedOrbit |= _angle - _orbitStart >= Math.Tau;
                if (CompletedOrbit && _angle >= _landingAngle - _angularSpeed * 10)
                {
                    _brakeStart = _angle;
                    _brakeRadius = Length(next.Position);
                    var omega = Dot(next.Velocity, Unit(Subtract(Scale(_east, Math.Cos(_angle)),
                        Scale(_up, Math.Sin(_angle))))) / _brakeRadius;
                    _brakeTicks = (int)Math.Round(2 * (_landingAngle - _angle) / omega / Dt);
                    Change(ProceduralFlightPhase.Brake);
                }
                break;
            case ProceduralFlightPhase.Brake when _legTick == _brakeTicks:
                Change(ProceduralFlightPhase.Descent);
                break;
            case ProceduralFlightPhase.Descent when _legTick == _climbTicks:
                Change(ProceduralFlightPhase.FinalApproach);
                break;
            case ProceduralFlightPhase.FinalApproach when next.Grounded:
                Change(ProceduralFlightPhase.Landed);
                break;
        }
    }

    private PlanetFlightState Track(PlanetVector target)
    {
        var gravity = Gravity(State.Position);
        var velocity = Scale(Subtract(target, State.Position), 1 / Dt);
        var thrust = Limit(Subtract(Scale(Subtract(velocity, State.Velocity), 1 / Dt), gravity), MaximumThrust);
        _proposedThrust = thrust;
        velocity = Add(State.Velocity, Scale(Add(gravity, thrust), Dt));
        return new(Add(State.Position, Scale(velocity, Dt)), velocity, State.Orientation);
    }

    private PlanetFlightState Coast()
    {
        _proposedThrust = default;
        var first = Gravity(State.Position);
        var position = Add(State.Position, Add(Scale(State.Velocity, Dt), Scale(first, 0.5 * Dt * Dt)));
        var velocity = Add(State.Velocity, Scale(Add(first, Gravity(position)), 0.5 * Dt));
        return new(position, velocity, State.Orientation);
    }

    private PlanetVector Gravity(PlanetVector position)
    {
        var radius = Length(position);
        return Scale(position, -_mu / (radius * radius * radius));
    }

    private void Change(ProceduralFlightPhase phase) { Phase = phase; _legTick = 0; }
    private double Angle(PlanetVector position) => Math.Atan2(Dot(position, _east), Dot(position, _up));
    private PlanetVector Circle(double radius, double angle) =>
        Scale(Add(Scale(_up, Math.Cos(angle)), Scale(_east, Math.Sin(angle))), radius);
    private static double Mix(double a, double b, double t) => a + (b - a) * t;
    private static double Smooth(double t) => t * t * t * (10 + t * (-15 + 6 * t));
    private static double RampIntegral(double t) => t * t * t * (1 - 0.5 * t);
}
