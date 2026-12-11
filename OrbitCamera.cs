using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// TEMA: camera orbită. Privește mereu spre o țintă și se mișcă pe o sferă în jurul ei.
/// Poziția pe sferă = distanța (raza) + azimutul (în jurul axei Y, ca yaw) + elevația (față de planul orizontal, ca pitch):
///   poziție = țintă + distanță · (cos el · cos az, sin el, cos el · sin az)
/// Comenzi: clic stânga ținut + mouse sau săgețile = rotire; rotița = distanța (nu FOV-ul);
/// W A S D = mută ținta în planul orizontal (bonus).
/// </summary>
public sealed class OrbitCamera : Camera
{
    // --- Starea camerei ---------------------------------------------------------

    public Vector3 Target { get; private set; }

    /// <summary>Distanța de la cameră la țintă (raza sferei), în unități de lume.</summary>
    public float Distance { get; private set; }

    /// <summary>Azimutul, în grade: rotația în jurul axei Y. 90° = camera în fața scenei, pe axa +Z.</summary>
    public float Azimuth { get; private set; }

    /// <summary>Elevația, în grade: unghiul deasupra planului orizontal. Limitat la ±MaxElevation.</summary>
    public float Elevation { get; private set; }

    // --- Parametri ----------------------------------------------------------------

    public const float MaxElevation = 89.0f;           // ca MaxPitch: la ±90° privirea ar fi paralelă cu "sus"
    public const float MinDistance = 2.0f;
    public const float MaxDistance = 40.0f;
    public float MouseSensitivity = 0.3f;              // grade pe pixel
    public float KeyRotateSpeed = 90.0f;               // grade pe secundă (săgeți)
    public float ZoomFactor = 0.9f;                    // un pas al rotiței înmulțește distanța cu 0,9 sau cu 1/0,9
    public float TargetSpeed = 4.0f;                   // unități pe secundă (W A S D)
    public float SprintFactor = 2.5f;

    private static readonly Vector3 WorldUp = Vector3.UnitY;
    private static readonly Vector3 StartTarget = new(0.0f, 1.0f, -3.0f);
    private const float StartDistance = 12.0f;
    private const float StartAzimuth = 90.0f;
    private const float StartElevation = 25.0f;

    public OrbitCamera()
    {
        Reset();
    }

    public override string Name => "orbită";

    /// <summary>Direcția de la țintă spre cameră (vector unitate).</summary>
    private Vector3 DirectionFromTarget
    {
        get
        {
            float az = MathHelper.DegreesToRadians(Azimuth);
            float el = MathHelper.DegreesToRadians(Elevation);
            return new Vector3(MathF.Cos(el) * MathF.Cos(az), MathF.Sin(el), MathF.Cos(el) * MathF.Sin(az));
        }
    }

    public override Vector3 Position => Target + Distance * DirectionFromTarget;

    /// <summary>Camera privește spre țintă: front = −(direcția țintă → cameră).</summary>
    public override Vector3 Front => -DirectionFromTarget;

    public override Matrix4 ViewMatrix => Matrix4.LookAt(Position, Target, WorldUp);

    public override void Update(KeyboardState keyboard, MouseState mouse, Vector2 mouseDelta, float dt)
    {
        // 1. Rotirea cu mouse-ul: doar cât timp butonul stâng este ținut.
        //    Tragem scena: mouse spre dreapta → camera ocolește ținta spre stânga (azimut crește).
        if (mouse.IsButtonDown(MouseButton.Left))
        {
            Azimuth += mouseDelta.X * MouseSensitivity;
            Elevation += mouseDelta.Y * MouseSensitivity;
        }

        // 2. Rotirea cu săgețile (viteză unghiulară × dt).
        float horizontal = (keyboard.IsKeyDown(Keys.Right) ? 1.0f : 0.0f) - (keyboard.IsKeyDown(Keys.Left) ? 1.0f : 0.0f);
        float vertical = (keyboard.IsKeyDown(Keys.Up) ? 1.0f : 0.0f) - (keyboard.IsKeyDown(Keys.Down) ? 1.0f : 0.0f);
        Azimuth -= horizontal * KeyRotateSpeed * dt;     // săgeata dreapta: camera trece spre +X
        Elevation += vertical * KeyRotateSpeed * dt;

        Elevation = Math.Clamp(Elevation, -MaxElevation, MaxElevation);
        Azimuth -= 360.0f * MathF.Floor(Azimuth / 360.0f);   // aducem azimutul în [0, 360)

        // 3. Rotița: distanța (nu FOV-ul). Multiplicativ: zoom-ul e proporțional cu cât suntem de departe.
        if (mouse.ScrollDelta.Y != 0.0f)
        {
            Distance = Math.Clamp(Distance * MathF.Pow(ZoomFactor, mouse.ScrollDelta.Y), MinDistance, MaxDistance);
        }

        // 4. Bonus: W A S D mută ținta în planul orizontal, relativ la direcția privirii.
        Vector3 forward = new(Front.X, 0.0f, Front.Z);
        if (forward.LengthSquared > 1e-8f) forward.Normalize();
        Vector3 right = Vector3.Cross(forward, WorldUp);

        Vector3 move = Vector3.Zero;
        if (keyboard.IsKeyDown(Keys.W)) move += forward;
        if (keyboard.IsKeyDown(Keys.S)) move -= forward;
        if (keyboard.IsKeyDown(Keys.D)) move += right;
        if (keyboard.IsKeyDown(Keys.A)) move -= right;
        if (move.LengthSquared > 1e-8f)
        {
            move.Normalize();
            float speed = TargetSpeed * (keyboard.IsKeyDown(Keys.LeftShift) ? SprintFactor : 1.0f);
            Target += move * speed * dt;
        }
    }

    /// <summary>
    /// Preia privirea unei camere FPS (bonus: comutare fără salt). Ținta devine punctul aflat la
    /// <paramref name="distance"/> în fața camerei. Din vectorul unitar țintă → cameră, o = −front:
    /// elevația = asin(o.y), azimutul = atan2(o.z, o.x).
    /// </summary>
    public void SetFromView(Vector3 position, Vector3 front, float distance)
    {
        front.Normalize();
        Distance = Math.Clamp(distance, MinDistance, MaxDistance);
        Target = position + front * Distance;

        Vector3 o = -front;
        Elevation = Math.Clamp(MathHelper.RadiansToDegrees(MathF.Asin(Math.Clamp(o.Y, -1.0f, 1.0f))), -MaxElevation, MaxElevation);
        Azimuth = MathHelper.RadiansToDegrees(MathF.Atan2(o.Z, o.X));
        Azimuth -= 360.0f * MathF.Floor(Azimuth / 360.0f);
    }

    public override void Reset()
    {
        Target = StartTarget;
        Distance = StartDistance;
        Azimuth = StartAzimuth;
        Elevation = StartElevation;
        FieldOfView = 60.0f;
    }

    public override IEnumerable<string> Describe()
    {
        Vector3 p = Position;
        yield return $"Ținta          : ({Target.X,6:F2}, {Target.Y,6:F2}, {Target.Z,6:F2})";
        yield return $"Distanța       : {Distance,6:F2}   (între {MinDistance} și {MaxDistance})";
        yield return $"Azimut / elev. : {Azimuth,6:F1}° / {Elevation,6:F1}°";
        yield return $"Poziție        : ({p.X,6:F2}, {p.Y,6:F2}, {p.Z,6:F2})";
    }
}
