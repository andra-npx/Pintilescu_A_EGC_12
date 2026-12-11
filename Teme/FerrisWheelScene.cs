// Varianta C: roata panoramică
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema 6, varianta C: roata panoramică.
///
/// Ierarhie (secțiunea 6):
///   butuc (pivot, se rotește)
///     ├─ sferă butuc, spițe, jantă (forme-copil; scalarea neuniformă stă pe ele, nu pe pivot)
///     └─ pivot cabină k  (poziție pe janta roții; rotația lui anulează rotația roții → cabina rămâne verticală)
///          └─ corpul cabinei, două tije de prindere
///
/// Animații (toate pe timpul de JOC, dt):
///   - viteza reală se apropie de cea țintă după v ← v + (v_țintă − v)·(1 − e^(−k·dt)), independent de FPS;
///   - tastele 1–8: Tween (EaseInOut) pe unghiul roții, pe drumul cel mai scurt (cel mult 180°);
///   - bonus: cabinele se leagănă (resort amortizat) când roata accelerează sau frânează.
/// </summary>
public sealed class FerrisWheelScene : Scene
{
    // --- Acțiunile scenei (apar în meniul H) ---------------------------------------------------
    private const string SpeedUp = "viteza țintă mai mare";
    private const string SpeedDown = "viteza țintă mai mică";
    private const string Stop = "oprește roata (lin)";
    private static readonly string[] CabinActions =
        Enumerable.Range(1, 8).Select(i => $"cabina {i} jos, la peron").ToArray();

    // --- Geometrie --------------------------------------------------------------------------------
    private const int CabinCount = 8;
    private const float HubY = 6.5f;          // înălțimea butucului
    private const float Radius = 4.5f;        // raza roții
    private const float PlaneZ = 0.45f;       // roata are două discuri (z = ±PlaneZ), cabinele stau între ele
    private const int RimSegments = 24;

    // --- Mișcare ------------------------------------------------------------------------------------
    private const float MaxSpeed = 90.0f;         // grade / secundă
    private const float TargetRate = 30.0f;       // cât se schimbă viteza țintă cât e ținută o săgeată (°/s per s)
    private const float Smoothing = 1.2f;         // k din formula v ← v + (v_țintă − v)(1 − e^(−k·dt))

    // Resortul amortizat al cabinelor (unghiuri în grade).
    private const float SwingStiffness = 12.0f;   // ω₀²
    private const float SwingDamping = 1.7f;      // 2·ζ·ω₀
    private const float SwingGain = 4.0f;         // cât de tare "trage" accelerația roții de cabină
    private const float MaxSwing = 30.0f;
    private const float MaxAlpha = 200.0f;        // limită de siguranță pentru accelerația unghiulară măsurată

    private SceneObject _hub = null!;
    private readonly SceneObject[] _pivots = new SceneObject[CabinCount];

    private float _angle;                 // unghiul roții, în grade
    private float _speed;                 // viteza unghiulară reală, °/s
    private float _target;                // viteza țintă, °/s
    private float _omega;                 // viteza unghiulară MĂSURATĂ în ultimul cadru (din schimbarea unghiului)

    private Tween? _snap;                 // animația "adu cabina jos" (null = roata merge liber)
    private int _snapCabin;

    private readonly float[] _swing = new float[CabinCount];
    private readonly float[] _swingVelocity = new float[CabinCount];

    public override string Name => "roata panoramică";

    public override IEnumerable<string> ActionNames =>
        new[] { SpeedUp, SpeedDown, Stop }.Concat(CabinActions);

    public override string Status
    {
        get
        {
            string snap = _snap != null ? $" → cabina {_snapCabin + 1}" : "";
            return $"v = {_speed:F0}°/s (țintă {_target:F0}) | la peron: cabina {CabinAtPlatform() + 1}{snap}";
        }
    }

    // ==========================================================================================
    //  Construirea scenei
    // ==========================================================================================

    public override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 6.5f, 17.0f);
        CameraTarget = new Vector3(0.0f, 5.3f, 0.0f);

        input.Bind(SpeedUp, Keys.Up);
        input.Bind(SpeedDown, Keys.Down);
        input.Bind(Stop, Keys.Space);
        for (int k = 0; k < CabinCount; k++)
        {
            input.Bind(CabinActions[k], (Keys)((int)Keys.D1 + k), (Keys)((int)Keys.KeyPad1 + k));
        }

        Mesh grid = AddMesh(Shapes.Grid(10, 1.0f, new Color4(0.30f, 0.33f, 0.38f, 1.0f)));
        Mesh cube = AddMesh(Shapes.ShadedCube());
        Mesh sphere = AddMesh(Shapes.ShadedSphere(1.0f, 32, 16));

        AddObject("podea", grid);

        BuildSupport(cube);
        BuildWheel(cube, sphere);
    }

    /// <summary>Peronul și cele două picioare în A (obiecte nemișcate, fără părinte).</summary>
    private void BuildSupport(Mesh cube)
    {
        var steel = new Color4(0.55f, 0.57f, 0.62f, 1.0f);

        SceneObject platform = AddObject("peron", cube);
        platform.Transform.Position = new Vector3(0.0f, 0.5f, 0.0f);
        platform.Transform.Scale = new Vector3(3.2f, 1.0f, 1.8f);
        platform.Tint = new Color4(0.45f, 0.40f, 0.35f, 1.0f);

        foreach (float z in new[] { -PlaneZ - 0.2f, PlaneZ + 0.2f })
        {
            Beam("picior stânga", cube, null, new Vector3(0.0f, HubY, z), new Vector3(-3.4f, 0.0f, z), 0.22f, steel);
            Beam("picior dreapta", cube, null, new Vector3(0.0f, HubY, z), new Vector3(3.4f, 0.0f, z), 0.22f, steel);
        }

        SceneObject axle = AddObject("axul", cube);
        axle.Transform.Position = new Vector3(0.0f, HubY, 0.0f);
        axle.Transform.Scale = new Vector3(0.25f, 0.25f, 2 * PlaneZ + 0.7f);
        axle.Tint = steel;
    }

    private void BuildWheel(Mesh cube, Mesh sphere)
    {
        // Pivotul butucului: nu are formă, doar se rotește și își poartă copiii.
        _hub = AddObject("butuc", null);
        _hub.Transform.Position = new Vector3(0.0f, HubY, 0.0f);

        SceneObject hubBall = AddObject("sferă butuc", sphere, _hub);
        hubBall.Transform.Scale = new Vector3(0.55f);
        hubBall.Tint = new Color4(0.9f, 0.9f, 0.95f, 1.0f);

        var rimColor = new Color4(0.85f, 0.85f, 0.9f, 1.0f);
        var spokeColor = new Color4(0.7f, 0.72f, 0.78f, 1.0f);

        foreach (float z in new[] { -PlaneZ, PlaneZ })
        {
            // Janta: segmente între puncte consecutive de pe cerc.
            for (int s = 0; s < RimSegments; s++)
            {
                Beam("jantă", cube, _hub, RimPoint(s * 360.0f / RimSegments, z),
                     RimPoint((s + 1) * 360.0f / RimSegments, z), 0.12f, rimColor, overlap: 1.04f);
            }
            // Spițele: de la centru la janta, câte una în dreptul fiecărei cabine.
            for (int k = 0; k < CabinCount; k++)
            {
                Beam("spiță", cube, _hub, new Vector3(0.0f, 0.0f, z), RimPoint(CabinAngle(k), z), 0.07f, spokeColor);
            }
        }

        // Cabinele: pivot (copil al butucului) + corp și tije (copii ai pivotului).
        for (int k = 0; k < CabinCount; k++)
        {
            SceneObject pivot = AddObject($"pivot cabină {k + 1}", null, _hub);
            pivot.Transform.Position = RimPoint(CabinAngle(k), 0.0f);
            _pivots[k] = pivot;

            SceneObject body = AddObject($"cabina {k + 1}", cube, pivot);
            body.Transform.Position = new Vector3(0.0f, -0.6f, 0.0f);
            body.Transform.Scale = new Vector3(0.9f, 0.6f, 2 * PlaneZ - 0.1f);
            body.Tint = ColorUtil.FromHsv(k / (float)CabinCount, 0.65f, 0.95f);

            foreach (float z in new[] { -PlaneZ, PlaneZ })
            {
                SceneObject hanger = AddObject($"tijă cabină {k + 1}", cube, pivot);
                hanger.Transform.Position = new Vector3(0.0f, -0.15f, z);
                hanger.Transform.Scale = new Vector3(0.06f, 0.3f, 0.06f);
                hanger.Tint = new Color4(0.7f, 0.72f, 0.78f, 1.0f);
            }
        }
    }

    private static float CabinAngle(int k) => k * 360.0f / CabinCount;   // unghiul cabinei k față de butuc

    private static Vector3 RimPoint(float degrees, float z)
    {
        float a = MathHelper.DegreesToRadians(degrees);
        return new Vector3(Radius * MathF.Cos(a), Radius * MathF.Sin(a), z);
    }

    /// <summary>
    /// Un segment subțire (cub întins) între două puncte aflate în același plan z = constant.
    /// Scalarea neuniformă (lungime × grosime × grosime) este pe forma-copil, nu pe un pivot cu copii.
    /// </summary>
    private SceneObject Beam(string name, Mesh cube, SceneObject? parent, Vector3 a, Vector3 b,
                             float thickness, Color4 tint, float overlap = 1.0f)
    {
        Vector3 d = b - a;
        SceneObject beam = AddObject(name, cube, parent);
        beam.Transform.Position = (a + b) * 0.5f;
        beam.Transform.Scale = new Vector3(d.Length * overlap, thickness, thickness);
        beam.Transform.Rotation = new Vector3(0.0f, 0.0f, MathHelper.RadiansToDegrees(MathF.Atan2(d.Y, d.X)));
        beam.Tint = tint;
        return beam;
    }

    // ==========================================================================================
    //  Actualizarea, la fiecare cadru (dt = timp de JOC)
    // ==========================================================================================

    public override void Update(float dt, Input input)
    {
        // 1. Input: doar acțiuni cu nume.
        float direction = input.Axis(SpeedDown, SpeedUp);   // acțiuni ȚINUTE → -1, 0, +1
        if (direction != 0.0f)
        {
            CancelSnap();
            _target = Math.Clamp(_target + direction * TargetRate * dt, -MaxSpeed, MaxSpeed);
        }
        if (input.WasPressed(Stop))
        {
            CancelSnap();
            _target = 0.0f;
        }
        for (int k = 0; k < CabinCount; k++)
        {
            if (input.WasPressed(CabinActions[k])) StartSnap(k);
        }

        // 2. Unghiul roții: fie urmează Tween-ul "cabina jos", fie viteza reală se apropie lin de cea țintă.
        float oldAngle = _angle;
        if (_snap != null)
        {
            _snap.Update(dt);
            _angle = _snap.Value.X;
            if (_snap.IsFinished)
            {
                _snap = null;
                _speed = 0.0f;
                _target = 0.0f;
                _angle = Wrap360(_angle);
            }
        }
        else
        {
            // Același rezultat la orice număr de cadre pe secundă (spre deosebire de v += (țintă − v)·k·dt).
            _speed += (_target - _speed) * (1.0f - MathF.Exp(-Smoothing * dt));
            if (_target == 0.0f && MathF.Abs(_speed) < 0.05f) _speed = 0.0f;   // nu ne apropiem la infinit de 0
            _angle = Wrap360(_angle + _speed * dt);
        }

        // 3. Resortul cabinelor (în pauză dt = 0: nimic nu se schimbă, evităm și împărțirea la 0).
        if (dt > 0.0f)
        {
            float omega = Wrap180(_angle - oldAngle) / dt;                       // viteza măsurată
            float alpha = Math.Clamp((omega - _omega) / dt, -MaxAlpha, MaxAlpha); // accelerația unghiulară
            _omega = omega;
            UpdateSwing(dt, alpha);
        }

        // 4. Ierarhia: butucul se rotește; fiecare pivot de cabină anulează rotația roții (+ leagănul).
        _hub.Transform.Rotation = new Vector3(0.0f, 0.0f, _angle);
        for (int k = 0; k < CabinCount; k++)
        {
            _pivots[k].Transform.Rotation = new Vector3(0.0f, 0.0f, -_angle + _swing[k]);
        }
    }

    /// <summary>
    /// Fiecare cabină este un pendul: φ'' = −ω₀²·φ − c·φ' + câștig·α·sin ψ,
    /// unde ψ este poziția cabinei pe cerc. Accelerația roții împinge cabina pe orizontală
    /// (la peron într-un sens, în vârf în sens opus), iar resortul o readuce în poziție.
    /// </summary>
    private void UpdateSwing(float dt, float alpha)
    {
        for (int k = 0; k < CabinCount; k++)
        {
            float psi = MathHelper.DegreesToRadians(CabinAngle(k) + _angle);
            float acceleration = -SwingStiffness * _swing[k] - SwingDamping * _swingVelocity[k]
                                 + SwingGain * alpha * MathF.Sin(psi);
            _swingVelocity[k] += acceleration * dt;      // Euler semi-implicit: întâi viteza,
            _swing[k] += _swingVelocity[k] * dt;         // apoi poziția
            if (MathF.Abs(_swing[k]) > MaxSwing)
            {
                _swing[k] = Math.Clamp(_swing[k], -MaxSwing, MaxSwing);
                _swingVelocity[k] = 0.0f;
            }
        }
    }

    /// <summary>Tasta 1–8: Tween pe unghiul roții, pe drumul cel mai scurt (cel mult 180°).</summary>
    private void StartSnap(int cabin)
    {
        // Cabina k este în lume la unghiul CabinAngle(k) + _angle; peronul este la -90° (jos).
        float wanted = -90.0f - CabinAngle(cabin);
        float delta = Wrap180(wanted - _angle);                   // în [-180, 180): drumul cel mai scurt
        float duration = 0.6f + MathF.Abs(delta) / 90.0f;         // drumuri lungi durează mai mult

        _snap = new Tween(new Vector3(_angle, 0.0f, 0.0f), new Vector3(_angle + delta, 0.0f, 0.0f),
                          duration, Easing.EaseInOut);
        _snapCabin = cabin;
        _speed = 0.0f;
        _target = 0.0f;
    }

    /// <summary>Oprește Tween-ul și reia mișcarea liberă de la viteza pe care o avea roata.</summary>
    private void CancelSnap()
    {
        if (_snap == null) return;
        _snap = null;
        _speed = _omega;
    }

    // --- Unghiuri ---------------------------------------------------------------------------------

    private static float Wrap360(float degrees) => degrees - 360.0f * MathF.Floor(degrees / 360.0f);        // [0, 360)
    private static float Wrap180(float degrees) => degrees - 360.0f * MathF.Floor((degrees + 180.0f) / 360.0f); // [-180, 180)

    /// <summary>Cabina cea mai apropiată de peron (punctul de jos al roții).</summary>
    private int CabinAtPlatform()
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int k = 0; k < CabinCount; k++)
        {
            float distance = MathF.Abs(Wrap180(CabinAngle(k) + _angle + 90.0f));
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = k;
            }
        }
        return best;
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Roata          : unghi {_angle:F1}°   viteza {_speed:F1}°/s   țintă {_target:F1}°/s";
        yield return $"Tween (1–8)    : {(_snap != null ? $"spre cabina {_snapCabin + 1}, progres {_snap.Progress:P0}" : "inactiv")}";
        yield return $"La peron       : cabina {CabinAtPlatform() + 1}";
        yield return $"Leagăn         : " + string.Join("  ", _swing.Select(s => $"{s:F0}°"));
    }
}
