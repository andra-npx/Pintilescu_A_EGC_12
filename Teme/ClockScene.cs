// Varianta A: ceasul analogic, desenat în întregime de un fragment shader (clock.frag)
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Tema, varianta A: un ceas analogic pe un singur dreptunghi (Quad). Tot desenul (cadran rotund, ramă,
/// 60 de gradații, orar, minutar, secundar) se calculează în clock.frag; C# trimite doar valori:
///   - unghiurile acelor (uHourAngle, uMinuteAngle, uSecondAngle), calculate din TIMPUL DE JOC;
///   - culorile temei (uFace, uRim, uTick, uHand, uSecondColor) și uNight, animate cu un Tween;
///   - 3 parametri reglabili cu săgețile: uRimWidth, uHandWidth, uTickLength.
/// Secundarul „sare” o dată pe secundă, cu o mișcare scurtă EaseOut. Space trece lin între ziua și noaptea.
/// Ceasul pornește la ora sistemului și merge cu timpul de joc: P îl oprește, [ și ] îl încetinesc / accelerează.
/// În afara cadranului dreptunghiul este transparent (Material.Transparent și alfa 0).
/// </summary>
public sealed class ClockScene : Scene
{
    private const string ToggleTheme = "ceas: zi / noapte";

    private const float JumpTime = 0.25f;      // cât durează săritura secundarului (secunde)
    private const float ThemeTime = 1.2f;      // cât durează trecerea zi <-> noapte (secunde)

    // Numele uniformelor de culoare și valorile lor pentru zi și pentru noapte (în aceeași ordine).
    private static readonly string[] ColorUniforms = { "uFace", "uRim", "uTick", "uHand", "uSecondColor" };
    private static readonly Vector3[] DayColors =
    {
        new(0.96f, 0.94f, 0.88f),   // cadran
        new(0.72f, 0.55f, 0.22f),   // ramă
        new(0.12f, 0.12f, 0.15f),   // gradații
        new(0.10f, 0.10f, 0.13f),   // orar și minutar
        new(0.85f, 0.15f, 0.12f),   // secundar
    };
    private static readonly Vector3[] NightColors =
    {
        new(0.05f, 0.07f, 0.14f),
        new(0.35f, 0.42f, 0.65f),
        new(0.85f, 0.90f, 1.00f),
        new(0.90f, 0.93f, 1.00f),
        new(1.00f, 0.55f, 0.20f),
    };

    private Material _clock = null!;
    private Tween _night = null!;     // 0 = zi, 1 = noapte
    private bool _isNight;
    private double _seconds;          // secundele scurse de la miezul nopții, în timp de joc

    public override string Name => "ceas (varianta A)";

    public override IEnumerable<string> ActionNames => new[] { ToggleTheme };

    public override string Status => $"{Hours:00}:{Minutes:00}:{Secs:00} | {(_isNight ? "noapte" : "zi")}";

    private int Hours => (int)(_seconds / 3600.0) % 24;
    private int Minutes => (int)(_seconds / 60.0) % 60;
    private int Secs => (int)_seconds % 60;

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 2.2f, 5.5f);
        CameraTarget = new Vector3(0.0f, 2.2f, 0.0f);

        input.Bind(ToggleTheme, Keys.Space);

        Mesh grid = AddMesh(Shapes.Grid(10, 1.0f, new Color4(0.30f, 0.33f, 0.38f, 1.0f)));
        Mesh quad = AddMesh(Shapes.Quad(3.0f, 3.0f));
        Mesh post = AddMesh(Shapes.ShadedCylinder(0.07f, 0.8f, 12));

        _clock = AddMaterial("ceas", "procedural.vert", "clock.frag")
            .Param("uRimWidth", 0.01f, 0.1f, 0.04f)
            .Param("uHandWidth", 0.005f, 0.03f, 0.012f)
            .Param("uTickLength", 0.5f, 1.5f, 1.0f);
        _clock.Transparent = true;   // în afara cadranului alfa = 0: se vede ce e în spate

        _night = Tween.Float(0.0f, 0.0f, ThemeTime, Easing.EaseInOut);
        _seconds = DateTime.Now.TimeOfDay.TotalSeconds;

        AddObject("podea", grid);
        AddObject("ceas", quad, _clock).Transform.Position = new Vector3(0.0f, 2.2f, 0.0f);
        SceneObject stand = AddObject("stâlp", post);
        stand.Transform.Position = new Vector3(0.0f, 0.4f, -0.05f);
        stand.Tint = new Color4(0.55f, 0.57f, 0.62f, 1.0f);

        UpdateUniforms();
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);

        _seconds += dt;   // timpul de joc: pauza și scara timpului funcționează

        if (input.WasPressed(ToggleTheme))
        {
            _isNight = !_isNight;
            _night.GoTo(_isNight ? 1.0f : 0.0f, ThemeTime);
            ConsolePanel.PrintMessage($"ceas: {(_isNight ? "noapte" : "zi")}");
        }
        _night.Update(dt);

        UpdateUniforms();
    }

    /// <summary>Calculează unghiurile acelor și culorile curente și le pune în uniformele materialului.</summary>
    private void UpdateUniforms()
    {
        // Unghiurile, în grade, măsurate de la ora 12, în sensul acelor de ceasornic.
        float hour = (float)(_seconds % 43200.0 / 43200.0 * 360.0);    // 12 ore = 360°
        float minute = (float)(_seconds % 3600.0 / 3600.0 * 360.0);    // 60 de minute = 360°

        // Secundarul: la începutul fiecărei secunde sare spre gradația următoare, în JumpTime secunde, cu EaseOut.
        double whole = Math.Floor(_seconds);
        float fraction = (float)(_seconds - whole);
        float t = MathF.Min(fraction / JumpTime, 1.0f);
        float second = (float)((whole % 60.0) - 1.0 + Easing.EaseOut(t)) * 6.0f;

        _clock.Uniforms.Set("uHourAngle", hour);
        _clock.Uniforms.Set("uMinuteAngle", minute);
        _clock.Uniforms.Set("uSecondAngle", second);

        // Tema: culorile merg lin de la zi la noapte, după valoarea tween-ului.
        float night = _night.Scalar;
        for (int i = 0; i < ColorUniforms.Length; i++)
        {
            _clock.Uniforms.Set(ColorUniforms[i], Vector3.Lerp(DayColors[i], NightColors[i], night));
        }
        _clock.Uniforms.Set("uNight", night);
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Ora            : {Hours:00}:{Minutes:00}:{Secs:00} (timp de joc, de la ora sistemului)";
        yield return $"Unghiuri       : orar {_clock.Uniforms.Get<float>("uHourAngle"):0.0}°, " +
                     $"minutar {_clock.Uniforms.Get<float>("uMinuteAngle"):0.0}°, " +
                     $"secundar {_clock.Uniforms.Get<float>("uSecondAngle"):0.0}°";
        yield return $"Tema           : {(_isNight ? "noapte" : "zi")} (uNight = {_night.Scalar:0.00})";
    }
}
