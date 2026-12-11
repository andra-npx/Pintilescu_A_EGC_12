// Varianta A: o scenă de noapte (piațeta cu fântână, case, 4 felinare, lună și lanternă)
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema, varianta A: o piațetă noaptea, luminată de trei feluri de lumină (shader: night.frag):
///   - LUNA: lumină direcțională (aceeași direcție peste tot, fără atenuare), slabă și albăstruie;
///   - 4 FELINARE: lumini punctiforme cu atenuare; pozițiile și intensitățile ajung în shader ca TABLOURI
///     de uniforme (uLampPos[i], uLampPower[i]); se aprind / sting lin, pe rând (tasta E, Tween pe intensitate);
///   - LANTERNA: lumină spot legată de cameră (din poziția camerei spre țintă), cu margine netedă (tasta C).
/// Bonus: felinarele pâlpâie, fiecare în alt ritm (tasta Q); ferestrele caselor sunt luminate (emisie: obiecte
/// desenate fără lumină). Obiecte scalate neuniform (case, acoperișuri, bănci, coroana copacului): matricea normalelor.
/// Timpul este cel de joc: pauza (P) și scara timpului ([ ]) funcționează și aici.
/// </summary>
public sealed class NightScene : Scene
{
    private const string ToggleLamps = "felinarele: aprinde / stinge pe rând";
    private const string ToggleFlash = "lanterna: pornită / oprită";
    private const string ToggleFlicker = "felinarele: pâlpâire pornită / oprită";

    private const int LampCount = 4;                  // trebuie să fie egal cu LAMPS din night.frag
    private const float LampFade = 1.2f;              // secunde: cât durează aprinderea unui felinar
    private const float LampDelay = 0.45f;            // secunde între două felinare consecutive

    private static readonly Vector3 MoonDir = Vector3.Normalize(new Vector3(0.35f, -0.5f, 0.8f));   // direcția în care merge lumina
    private static readonly Vector3 LampColor = new(1.0f, 0.74f, 0.42f);                           // lumină caldă

    private Material _night = null!;

    // Felinarele: poziția luminii, intensitatea animată (Tween), obiectul-bec și ritmul pâlpâirii.
    private readonly Vector3[] _lampPos = new Vector3[LampCount];
    private readonly Tween[] _lampPower = new Tween[LampCount];
    private readonly float[] _lampDelay = new float[LampCount];     // cât mai așteaptă până pornește tranziția lui
    private readonly SceneObject[] _bulbs = new SceneObject[LampCount];
    private readonly float[] _flickerRate = { 9.0f, 12.5f, 7.3f, 15.1f };
    private readonly float[] _flickerPhase = { 0.0f, 1.7f, 3.1f, 4.6f };
    private bool _lampsOn;
    private bool _flicker = true;

    private Tween _flash = null!;
    private bool _flashOn = true;

    private float _time;   // timpul de joc al scenei (pâlpâirea)

    public override string Name => "noapte (varianta A)";

    public override IEnumerable<string> ActionNames => new[] { ToggleLamps, ToggleFlash, ToggleFlicker };

    public override string Status
    {
        get
        {
            int lit = _lampPower.Count(t => t.Scalar > 0.5f);
            return $"felinare aprinse: {lit}/{LampCount} | lanterna: {(_flashOn ? "da" : "nu")}";
        }
    }

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 6.0f, 13.0f);
        CameraTarget = new Vector3(0.0f, 1.2f, 0.0f);

        input.Bind(ToggleLamps, Keys.E);
        input.Bind(ToggleFlash, Keys.C);
        input.Bind(ToggleFlicker, Keys.Q);

        // --- Materialul: 4 parametri reglabili cu săgețile ------------------------------------------
        _night = AddMaterial("noapte", "phong.vert", "night.frag")
            .Param("uKs", 0.0f, 1.5f, 0.35f)
            .Param("uShininess", 1.0f, 128.0f, 24.0f)
            .Param("uMoonStrength", 0.0f, 1.5f, 0.35f)
            .Param("uSpotAngle", 5.0f, 60.0f, 22.0f);

        _night.Uniforms.Set("uAmbient", new Vector3(0.045f, 0.055f, 0.1f));
        _night.Uniforms.Set("uMoonDir", MoonDir);
        _night.Uniforms.Set("uMoonColor", new Vector3(0.45f, 0.55f, 0.95f));
        _night.Uniforms.Set("uLampColor", LampColor);

        // --- Formele ---------------------------------------------------------------------------------
        Mesh cube = AddMesh(Shapes.Cube());
        Mesh ground = AddMesh(Shapes.Quad(44.0f, 34.0f));
        Mesh basin = AddMesh(Shapes.Cylinder(1.7f, 0.45f, 40));
        Mesh column = AddMesh(Shapes.Cylinder(0.22f, 1.7f, 20));
        Mesh pole = AddMesh(Shapes.Cylinder(0.07f, 3.0f, 12));
        Mesh trunk = AddMesh(Shapes.Cylinder(0.18f, 1.6f, 12));
        Mesh ball = AddMesh(Shapes.Sphere(0.5f, 24, 12));
        Mesh bulb = AddMesh(Shapes.Sphere(0.17f, 16, 8));
        Mesh moon = AddMesh(Shapes.Sphere(3.0f, 32, 16));
        Mesh roof = AddMesh(BuildPyramid());

        // --- Obiectele -------------------------------------------------------------------------------
        SceneObject floor = AddObject("pavaj", ground, _night);
        floor.Transform.Rotation = new Vector3(-90, 0, 0);   // din planul XY în planul XZ, cu fața în sus
        floor.Tint = new Color4(0.42f, 0.42f, 0.46f, 1.0f);
        floor.ShowNormals = false;

        // Fântâna din centru.
        Place("bazin", basin, new Vector3(0, 0.225f, 0), Vector3.One, new Color4(0.55f, 0.55f, 0.6f, 1));
        Place("coloană", column, new Vector3(0, 0.85f, 0), Vector3.One, new Color4(0.6f, 0.6f, 0.65f, 1));
        Place("vârf fântână", ball, new Vector3(0, 1.85f, 0), new Vector3(0.7f, 0.5f, 0.7f), new Color4(0.6f, 0.62f, 0.68f, 1));

        // Casele (cuburi scalate NEUNIFORM) și acoperișurile lor.
        (Vector3 Pos, Vector3 Size, Color4 Wall)[] houses =
        {
            (new Vector3(-8.0f, 0, -8.0f), new Vector3(4.2f, 3.6f, 3.4f), new Color4(0.75f, 0.55f, 0.45f, 1)),
            (new Vector3(-2.6f, 0, -9.0f), new Vector3(3.2f, 4.6f, 3.0f), new Color4(0.55f, 0.6f, 0.75f, 1)),
            (new Vector3(3.2f, 0, -8.5f), new Vector3(4.0f, 3.2f, 3.6f), new Color4(0.7f, 0.7f, 0.55f, 1)),
            (new Vector3(9.0f, 0, -7.5f), new Vector3(3.4f, 4.0f, 3.2f), new Color4(0.6f, 0.72f, 0.6f, 1)),
        };
        for (int i = 0; i < houses.Length; i++)
        {
            var (pos, size, wall) = houses[i];
            Place($"casă {i + 1}", cube, pos + new Vector3(0, size.Y / 2, 0), size, wall);
            SceneObject r = Place($"acoperiș {i + 1}", roof, pos + new Vector3(0, size.Y, 0),
                                  new Vector3(size.X * 1.1f, 1.7f, size.Z * 1.1f), new Color4(0.45f, 0.2f, 0.18f, 1));
            r.Transform.Rotation = new Vector3(0, 0, 0);

            // Ferestre luminate: emisie, adică obiecte desenate FĂRĂ lumină (materialul de bază), cu culoare caldă.
            // Unele rămân stinse.
            float frontZ = pos.Z + size.Z / 2 + 0.03f;
            for (int w = 0; w < 2; w++)
            {
                bool lit = (i + w) % 3 != 2;
                var window = AddObject($"fereastră {i + 1}.{w + 1}", cube);
                window.Transform.Position = new Vector3(pos.X + (w == 0 ? -0.28f : 0.28f) * size.X, size.Y * 0.55f, frontZ);
                window.Transform.Scale = new Vector3(0.7f, 0.9f, 0.06f);
                window.Tint = lit ? new Color4(1.0f, 0.82f, 0.45f, 1) : new Color4(0.06f, 0.07f, 0.1f, 1);
                window.ShowNormals = false;
            }
        }

        // Bănci (cuburi scalate neuniform) și un copac.
        Place("bancă stânga", cube, new Vector3(-4.0f, 0.3f, 0.5f), new Vector3(2.0f, 0.18f, 0.55f), new Color4(0.4f, 0.28f, 0.18f, 1));
        SceneObject bench2 = Place("bancă dreapta", cube, new Vector3(4.0f, 0.3f, 0.5f), new Vector3(2.0f, 0.18f, 0.55f), new Color4(0.4f, 0.28f, 0.18f, 1));
        bench2.Transform.Rotation = new Vector3(0, 20, 0);
        Place("trunchi", trunk, new Vector3(-6.5f, 0.8f, 3.5f), Vector3.One, new Color4(0.33f, 0.22f, 0.14f, 1));
        Place("coroană", ball, new Vector3(-6.5f, 2.6f, 3.5f), new Vector3(2.6f, 3.2f, 2.6f), new Color4(0.18f, 0.4f, 0.2f, 1));

        // Felinarele: stâlp + bec. Becul NU folosește materialul de noapte: se desenează fără lumină,
        // iar luminozitatea lui urmează intensitatea felinarului (Update).
        var lampXZ = new[] { new Vector2(-5.5f, 4.0f), new Vector2(5.5f, 4.0f), new Vector2(-5.5f, -3.5f), new Vector2(5.5f, -3.5f) };
        for (int i = 0; i < LampCount; i++)
        {
            Place($"stâlp {i + 1}", pole, new Vector3(lampXZ[i].X, 1.5f, lampXZ[i].Y), Vector3.One, new Color4(0.12f, 0.12f, 0.14f, 1));
            _lampPos[i] = new Vector3(lampXZ[i].X, 3.2f, lampXZ[i].Y);

            _bulbs[i] = AddObject($"bec {i + 1}", bulb);
            _bulbs[i].Transform.Position = _lampPos[i];
            _bulbs[i].ShowNormals = false;

            _lampPower[i] = Tween.Float(0.0f, 0.0f, 1.0f, Easing.EaseInOut);   // început: stinse
            _night.Uniforms.Set($"uLampPos[{i}]", _lampPos[i]);
            _night.Uniforms.Set($"uLampPower[{i}]", 0.0f);
        }

        // Luna: o sferă mare, departe, în direcția DIN care vine lumina (opusul lui MoonDir).
        SceneObject moonObj = AddObject("lună", moon);
        moonObj.Transform.Position = -MoonDir * 55.0f;
        moonObj.Tint = new Color4(0.92f, 0.94f, 1.0f, 1);
        moonObj.ShowNormals = false;

        // Lanterna începe pornită.
        _flash = Tween.Float(1.0f, 1.0f, 1.0f, Easing.EaseInOut);
        _night.Uniforms.Set("uSpotPower", 1.0f);
        _night.Uniforms.Set("uSpotPos", CameraPosition);
        _night.Uniforms.Set("uSpotDir", CameraTarget - CameraPosition);

        // Felinarele pornesc singure, pe rând, la încărcarea scenei.
        SetLamps(true, announce: false);
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);
        _time += dt;

        if (input.WasPressed(ToggleLamps)) SetLamps(!_lampsOn, announce: true);
        if (input.WasPressed(ToggleFlash))
        {
            _flashOn = !_flashOn;
            _flash.GoTo(_flashOn ? 1.0f : 0.0f, 0.5f);
            ConsolePanel.PrintMessage($"lanterna: {(_flashOn ? "pornită" : "oprită")}");
        }
        if (input.WasPressed(ToggleFlicker))
        {
            _flicker = !_flicker;
            ConsolePanel.PrintMessage($"pâlpâirea felinarelor: {(_flicker ? "pornită" : "oprită")}");
        }

        // --- Felinarele: tranziții lente, pe rând; intensitatea (cu pâlpâire) merge în uniforma tabloului ---
        for (int i = 0; i < LampCount; i++)
        {
            if (_lampDelay[i] > 0.0f)
            {
                _lampDelay[i] -= dt;
                if (_lampDelay[i] <= 0.0f) _lampPower[i].GoTo(_lampsOn ? 1.0f : 0.0f, LampFade);
            }
            _lampPower[i].Update(dt);

            float power = _lampPower[i].Scalar;
            if (_flicker && power > 0.0f)
            {
                float t = _time * _flickerRate[i] + _flickerPhase[i];
                power *= 1.0f + 0.06f * MathF.Sin(t) + 0.04f * MathF.Sin(2.7f * t + 1.0f);
            }
            _night.Uniforms.Set($"uLampPower[{i}]", power);

            // Becul: aproape negru când felinarul e stins, foarte luminos când e aprins.
            float glow = 0.1f + 1.15f * power;
            _bulbs[i].Tint = new Color4(LampColor.X * glow, LampColor.Y * glow, LampColor.Z * glow, 1.0f);
        }

        // --- Lanterna: din camera spre țintă (dacă mișcăm camera, mișcăm lanterna) ----------------------
        _flash.Update(dt);
        Vector3 eye = Camera.Position;
        _night.Uniforms.Set("uSpotPos", eye);
        _night.Uniforms.Set("uSpotDir", Camera.Target - eye);
        _night.Uniforms.Set("uSpotPower", _flash.Scalar);
    }

    /// <summary>Aprinde sau stinge felinarele, unul după altul (fiecare tranziție pornește cu o mică întârziere).</summary>
    private void SetLamps(bool on, bool announce)
    {
        _lampsOn = on;
        for (int i = 0; i < LampCount; i++)
        {
            // Se aprind de la stânga la dreapta; se sting în ordine inversă.
            _lampDelay[i] = (on ? i : LampCount - 1 - i) * LampDelay + 0.001f;
        }
        if (announce) ConsolePanel.PrintMessage($"felinarele: se {(on ? "aprind" : "sting")}");
    }

    public override IEnumerable<string> Describe()
    {
        yield return $"Obiecte        : {Objects.Count}   materiale: {Materials.Count}";
        yield return $"Luna           : lumină direcțională, direcția ({MoonDir.X:0.00}, {MoonDir.Y:0.00}, {MoonDir.Z:0.00})";
        for (int i = 0; i < LampCount; i++)
        {
            yield return $"Felinar {i + 1}     : poziția ({_lampPos[i].X:0.0}, {_lampPos[i].Y:0.0}, {_lampPos[i].Z:0.0}), " +
                         $"intensitate {_lampPower[i].Scalar:0.00}";
        }
        Vector3 eye = Camera.Position;
        yield return $"Lanterna       : din ({eye.X:0.0}, {eye.Y:0.0}, {eye.Z:0.0}) spre țintă, intensitate {_flash.Scalar:0.00}, " +
                     $"pâlpâire {(_flicker ? "pornită" : "oprită")}";
    }

    // --- Ajutătoare ------------------------------------------------------------------------------------

    /// <summary>Un obiect luminat (materialul de noapte) cu poziție, scalare și culoare.</summary>
    private SceneObject Place(string name, Mesh mesh, Vector3 position, Vector3 scale, Color4 tint)
    {
        SceneObject obj = AddObject(name, mesh, _night);
        obj.Transform.Position = position;
        obj.Transform.Scale = scale;
        obj.Tint = tint;
        return obj;
    }

    /// <summary>
    /// O piramidă cu baza pătrată (latura 1, în planul y = 0) și vârful în (0, 1, 0), construită de noi.
    /// Fețele laterale au muchii dure: vârfurile se despart cu Shapes.Faceted, care apelează ComputeNormals
    /// (aici normala fiecărui triunghi iese corectă doar dacă vârfurile lui sunt în sens trigonometric,
    /// privind fața din afară).
    /// </summary>
    private static Mesh BuildPyramid()
    {
        Vector3[] p =
        {
            new(-0.5f, 0, 0.5f), new(0.5f, 0, 0.5f), new(0.5f, 0, -0.5f), new(-0.5f, 0, -0.5f),   // baza
            new(0, 1, 0),                                                                          // vârful
        };
        var vertices = new float[p.Length * Mesh.FloatsPerVertex];
        for (int i = 0; i < p.Length; i++)
        {
            int o = i * Mesh.FloatsPerVertex;
            vertices[o] = p[i].X; vertices[o + 1] = p[i].Y; vertices[o + 2] = p[i].Z;
            vertices[o + 3] = vertices[o + 4] = vertices[o + 5] = 1.0f;   // culoare albă (culoarea vine din Tint)
            vertices[o + 6] = p[i].X + 0.5f; vertices[o + 7] = p[i].Z + 0.5f;
            vertices[o + 9] = 1.0f;   // normala provizorie; o calculează ComputeNormals
        }
        uint[] indices =
        {
            0, 1, 4,   // +Z
            1, 2, 4,   // +X
            2, 3, 4,   // -Z
            3, 0, 4,   // -X
            0, 3, 2,   // baza (spre -Y)
            2, 1, 0,
        };
        var shared = new Mesh(vertices, indices);
        Mesh faceted = Shapes.Faceted(shared);
        shared.Dispose();
        return faceted;
    }
}
