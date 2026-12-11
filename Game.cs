using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Fereastra aplicației și bucla principală (main game loop).
/// Față de laboratorul 3: o scenă cu mai multe obiecte, fiecare cu matricea lui model,
/// o cameră cu matricele view și projection, tastatura și mouse-ul.
/// </summary>
public class Game : GameWindow
{
    // Obiecte care NU depind de OpenGL pot fi create imediat.
    private readonly Camera _camera = new();

    // Obiectele care folosesc OpenGL se creează în OnLoad (abia atunci există contextul OpenGL).
    private Shader _shader = null!;
    private readonly List<SceneObject> _scene = new();
    private readonly List<Transform2D> _initialTransforms = new();   // pentru tasta R

    // Starea aplicației (se modifică în OnUpdateFrame, se folosește în OnRenderFrame).
    private int _selected;            // indexul obiectului selectat în _scene (tasta Tab)
    private bool _wireframe;          // contur (true) sau plin (false)

    // T4 (facultativ): pivotul rotației și un marcaj mic care arată unde se află.
    private Vector2? _pivot;
    private Mesh _pivotMarker = null!;

    // T5 (facultativ): satelitul obiectului selectat.
    private Mesh _satellite = null!;
    private float _orbitAngle;                                   // unghiul orbitei, în grade
    private const float OrbitRadius = 1.2f;                      // distanța față de obiectul selectat
    private const float OrbitSpeed = 360.0f / 4.0f;              // o rotație completă la 4 secunde

    // Contoare afișate în titlul ferestrei.
    private readonly string _baseTitle;
    private double _secondTimer;
    private int _frames, _lastFrames;
    private bool _titleDirty = true;

    public Game(int width, int height, string title)
        : base(GameWindowSettings.Default,
               new NativeWindowSettings
               {
                   ClientSize = new Vector2i(width, height),
                   Title = title,
                   APIVersion = new Version(3, 3),          // cerem OpenGL 3.3 ...
                   Profile = ContextProfile.Core,           // ... profil Core (fără modul imediat)
                   Flags = ContextFlags.ForwardCompatible
               })
    {
        _baseTitle = title;
        VSync = VSyncMode.On;   // swap-ul bufferelor așteaptă reîmprospătarea monitorului
    }

    /// <summary>Apelată O SINGURĂ DATĂ, după crearea ferestrei și a contextului OpenGL.</summary>
    protected override void OnLoad()
    {
        base.OnLoad();

        Console.WriteLine($"OpenGL  : {GL.GetString(StringName.Version)}");
        Console.WriteLine($"Renderer: {GL.GetString(StringName.Renderer)}");

        GL.Viewport(0, 0, ClientSize.X, ClientSize.Y);
        _camera.Resize(ClientSize.X, ClientSize.Y);

        _shader = Shader.FromFiles("Shaders/shader.vert", "Shaders/shader.frag");

        // Scena: aceleași forme din laboratorul 3, acum plasate în lume prin Transform2D.
        // Depth (z) contează doar în perspectivă (tasta O, secțiunea 7.2).
        AddObject("pătrat", Shapes.Quad(),
                  new Transform2D { Position = new Vector2(-1.8f, -1.0f), Depth = -3.0f });
        AddObject("triunghi", Shapes.Triangle(),
                  new Transform2D { Position = new Vector2(-1.2f, 1.0f) });
        AddObject("hexagon", Shapes.RegularPolygon(6, 0.5f),
                  new Transform2D { Position = new Vector2(2.0f, 1.0f) });
        AddObject("cerc", Shapes.RegularPolygon(64, 0.5f),
                  new Transform2D { Position = new Vector2(0.8f, -0.6f), Depth = 2.0f });

        _pivotMarker = Shapes.RegularPolygon(4, 0.06f);   // T4
        _satellite = Shapes.Triangle();                   // T5
    }

    /// <summary>Adaugă un obiect în scenă și reține transformarea lui inițială (pentru tasta R).</summary>
    private void AddObject(string name, Mesh mesh, Transform2D transform)
    {
        _scene.Add(new SceneObject(name, mesh, transform));
        _initialTransforms.Add(transform.Clone());
    }

    /// <summary>Apelată când se schimbă dimensiunea ferestrei.</summary>
    protected override void OnResize(ResizeEventArgs e)
    {
        base.OnResize(e);

        GL.Viewport(0, 0, e.Width, e.Height);   // zona ferestrei în care se desenează
        _camera.Resize(e.Width, e.Height);      // proiecția se adaptează la noul raport de aspect
    }

    /// <summary>Apelată la fiecare iterație a buclei: LOGICA aplicației (intrări, mișcare, timp).</summary>
    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);

        if (KeyboardState.IsKeyDown(Keys.Escape))
        {
            Close();
        }

        // --- Obiectul selectat: tastatura (secțiunea 8) ------------------------------

        float dt = (float)args.Time;
        SceneObject sel = _scene[_selected];

        // Shift ținut apăsat: toate mișcările obiectului sunt de 3 ori mai rapide (T2).
        float boost = KeyboardState.IsKeyDown(Keys.LeftShift) ? 3.0f : 1.0f;

        float moveSpeed = 2.0f * boost;   // unități de lume pe secundă
        if (KeyboardState.IsKeyDown(Keys.Left))  sel.Transform.Position.X -= moveSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.Right)) sel.Transform.Position.X += moveSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.Down))  sel.Transform.Position.Y -= moveSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.Up))    sel.Transform.Position.Y += moveSpeed * dt;

        // T2: Q / E rotesc obiectul (90° pe secundă; Q = sens trigonometric, E = sens orar).
        const float rotateSpeed = 90.0f;   // grade pe secundă
        if (KeyboardState.IsKeyDown(Keys.Q)) sel.Transform.Rotation += rotateSpeed * boost * dt;
        if (KeyboardState.IsKeyDown(Keys.E)) sel.Transform.Rotation -= rotateSpeed * boost * dt;

        // T2: Z / X micșorează / măresc uniform, cu un factor de 1,5 pe secundă.
        // Scalarea se face prin ÎNMULȚIRE, nu prin adunare: prin adunare (de exemplu -0,5 pe secundă) scara ar
        // ajunge la 0 și apoi la valori negative, iar un factor de scară negativ OGLINDEȘTE forma (obiectul ar
        // dispărea și ar reapărea întors). Prin înmulțire scara se apropie de 0 fără să-l atingă, iar mărirea
        // și micșorarea sunt simetrice (x · f^dt · f^(-dt) = x). Factorul f pe secundă se aplică pe un cadru
        // de durată dt ca f^dt (MathF.Pow), deci rezultatul nu depinde de numărul de cadre pe secundă.
        const float scaleFactor = 1.5f;    // pe secundă
        float scaleStep = MathF.Pow(scaleFactor, boost * dt);
        if (KeyboardState.IsKeyDown(Keys.X)) sel.Transform.Scale *= scaleStep;
        if (KeyboardState.IsKeyDown(Keys.Z)) sel.Transform.Scale /= scaleStep;
        sel.Transform.Scale = new Vector2(Math.Clamp(sel.Transform.Scale.X, 0.1f, 10.0f),
                                          Math.Clamp(sel.Transform.Scale.Y, 0.1f, 10.0f));

        if (KeyboardState.IsKeyPressed(Keys.Tab)) _selected = (_selected + 1) % _scene.Count;
        if (KeyboardState.IsKeyPressed(Keys.O))   _camera.IsPerspective = !_camera.IsPerspective;
        if (KeyboardState.IsKeyPressed(Keys.F))   _wireframe = !_wireframe;
        if (KeyboardState.IsKeyPressed(Keys.R))   ResetScene();

        if (KeyboardState.IsKeyPressed(Keys.Tab) || KeyboardState.IsKeyPressed(Keys.O) ||
            KeyboardState.IsKeyPressed(Keys.R))
        {
            _titleDirty = true;
        }

        // --- Obiectul selectat: mouse-ul (secțiunea 9) -------------------------------

        // T3: la clic stânga, obiectul selectat se mută în punctul din lume aflat sub cursor.
        //     Se schimbă doar Position.X și Position.Y; Depth rămâne neschimbat.
        if (MouseState.IsButtonPressed(MouseButton.Left))
        {
            sel.Transform.Position = ScreenToWorld(MouseState.Position, sel.Transform.Depth);
        }

        // T4: clic dreapta stabilește pivotul în punctul din lume aflat sub cursor.
        if (MouseState.IsButtonPressed(MouseButton.Right))
        {
            _pivot = ScreenToWorld(MouseState.Position, sel.Transform.Depth);
        }

        // T4: cât timp P este ținută, obiectul selectat se rotește în jurul pivotului, cu 90° pe secundă.
        //     Rotația în jurul pivotului = T(-pivot) · R · T(pivot) (secțiunea 5.2), aplicată poziției:
        //     vectorul pivot → obiect se rotește cu unghiul, apoi se adună înapoi pivotul.
        //     Unghiul propriu crește cu aceeași valoare: obiectul "privește" mereu spre pivot la fel (ca Luna).
        if (_pivot.HasValue && KeyboardState.IsKeyDown(Keys.P))
        {
            float angle = rotateSpeed * boost * dt;                    // grade
            float radians = MathHelper.DegreesToRadians(angle);
            float cos = MathF.Cos(radians), sin = MathF.Sin(radians);

            Vector2 d = sel.Transform.Position - _pivot.Value;         // pivotul adus în origine
            Vector2 rotated = new(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos);
            sel.Transform.Position = _pivot.Value + rotated;           // pivotul dus înapoi
            sel.Transform.Rotation += angle;
        }

        // T5: satelitul face o rotație completă la 4 secunde (nu depinde de Shift).
        _orbitAngle = (_orbitAngle + OrbitSpeed * dt) % 360.0f;

        // --- Camera: tastatura și rotița (secțiunea 6.2) -----------------------------

        float camSpeed = 3.0f / _camera.Zoom;                    // unități de lume pe secundă
        if (KeyboardState.IsKeyDown(Keys.A)) _camera.Position.X -= camSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.D)) _camera.Position.X += camSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.S)) _camera.Position.Y -= camSpeed * dt;
        if (KeyboardState.IsKeyDown(Keys.W)) _camera.Position.Y += camSpeed * dt;

        _camera.Zoom *= MathF.Pow(1.1f, MouseState.ScrollDelta.Y);   // un pas al rotiței = ±10 %
        _camera.Zoom = Math.Clamp(_camera.Zoom, 0.1f, 10.0f);

        // --- Titlul ferestrei: obiectul selectat, proiecția, cadre pe secundă --------

        _secondTimer += args.Time;
        if (_secondTimer >= 1.0)
        {
            _lastFrames = _frames;
            _frames = 0;
            _secondTimer -= 1.0;
            _titleDirty = true;
        }

        if (_titleDirty)
        {
            string projection = _camera.IsPerspective ? "perspectivă" : "ortografică";
            Title = $"{_baseTitle} | selectat: {_scene[_selected].Name} | proiecție {projection} | FPS: {_lastFrames}";
            _titleDirty = false;
        }
    }

    /// <summary>Apelată la fiecare iterație a buclei: DESENAREA unui cadru.</summary>
    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);
        _frames++;

        // 1. Ștergem imaginea veche din back buffer.
        GL.ClearColor(0.12f, 0.14f, 0.18f, 1.0f);
        GL.Clear(ClearBufferMask.ColorBufferBit);

        // 2. Starea de rasterizare și programul shader.
        SetWireframe(_wireframe);
        _shader.Use();

        // 3. View și projection sunt aceleași pentru toate obiectele: le trimitem o singură dată.
        _shader.SetMatrix4("uView", _camera.ViewMatrix);
        _shader.SetMatrix4("uProjection", _camera.ProjectionMatrix);

        // 4. Fiecare obiect: matricea lui model, nuanța, apoi desenarea.
        foreach (SceneObject obj in _scene)
        {
            _shader.SetMatrix4("uModel", obj.Transform.ModelMatrix);
            _shader.SetColor("uTint", obj.Tint);
            obj.Mesh.Draw();
        }

        // T5: satelitul obiectului selectat. Matricea lui model = transformarea locală (față de "părinte")
        //     înmulțită cu matricea model a părintelui (nota din secțiunea 5.3): modelCopil = local * modelParinte.
        //     Local: scalare 0,3 -> translație (1,2; 0) -> rotație cu unghiul orbitei (ca în Fig. 3b).
        //     Orbita este deci cerc în jurul centrului obiectului selectat, iar când acesta este scalat, rotit
        //     sau mutat, satelitul îl urmează.
        // T5, comentariu cerut: când obiectul selectat este scalat, orbita se scalează odată cu el (raza 1,2 devine
        //     1,2 · scară, iar satelitul se micșorează / mărește la fel), pentru că matricea părintelui se aplică
        //     ȘI translației locale (1,2; 0), nu doar formei. La o scalare neuniformă orbita devine elipsă
        //     (distanța se scalează diferit pe x și pe y, în sistemul de axe rotit al părintelui).
        Matrix4 local = Matrix4.CreateScale(0.3f, 0.3f, 1.0f)
                      * Matrix4.CreateTranslation(OrbitRadius, 0.0f, 0.0f)
                      * Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(_orbitAngle));
        _shader.SetMatrix4("uModel", local * _scene[_selected].Transform.ModelMatrix);
        _shader.SetColor("uTint", new Color4(1.0f, 0.7f, 0.3f, 1.0f));
        _satellite.Draw();

        // T4: marcajul pivotului (un mic romb roșu, desenat la adâncimea obiectului selectat).
        if (_pivot.HasValue)
        {
            _shader.SetMatrix4("uModel", Matrix4.CreateRotationZ(MathF.PI / 4.0f)
                                       * Matrix4.CreateTranslation(_pivot.Value.X, _pivot.Value.Y, _scene[_selected].Transform.Depth));
            _shader.SetColor("uTint", new Color4(1.0f, 0.2f, 0.2f, 1.0f));
            _pivotMarker.Draw();
        }

        // 5. Afișăm cadrul terminat: back buffer <-> front buffer.
        SwapBuffers();
    }

    /// <summary>Apelată O SINGURĂ DATĂ, la închiderea ferestrei: eliberăm resursele GPU.</summary>
    protected override void OnUnload()
    {
        foreach (SceneObject obj in _scene)
        {
            obj.Dispose();
        }
        _pivotMarker.Dispose();
        _satellite.Dispose();
        _shader.Dispose();

        base.OnUnload();
    }

    /// <summary>
    /// Transformă poziția mouse-ului (pixeli, origine stânga-sus) în coordonate de lume, pe planul z = <paramref name="planeZ"/>
    /// (adâncimea obiectului). În proiecția ortografică x și y nu depind de planul ales; în perspectivă, raza care trece
    /// prin pixel este intersectată cu planul (nota din secțiunea 9.2), deci obiectul ajunge sub cursor și acolo.
    /// </summary>
    private Vector2 ScreenToWorld(Vector2 mousePixels, float planeZ = 0.0f)
    {
        // Pasul 1: pixel -> NDC (inversa transformării viewport). Cu ClientSize (zona de desenare), nu cu Size.
        // T3, comentariu cerut: apare "1 -" la y pentru că axa y a mouse-ului (și a sistemului de operare) are originea
        // în colțul stânga-SUS și crește în JOS, în timp ce în NDC y crește în SUS. Fără inversare, clicul ar ajunge
        // în punctul simetric față de axa orizontală.
        float xNdc = 2.0f * mousePixels.X / ClientSize.X - 1.0f;
        float yNdc = 1.0f - 2.0f * mousePixels.Y / ClientSize.Y;

        // Pasul 2: NDC -> lume, cu inversa lui view * projection, recalculată la fiecare clic
        // (camera sau fereastra s-ar fi putut schimba între timp).
        Matrix4 inverse = (_camera.ViewMatrix * _camera.ProjectionMatrix).Inverted();

        // Două puncte ale razei (planul near: z_ndc = -1, planul far: z_ndc = 1), cu împărțire la w.
        Vector4 near = new Vector4(xNdc, yNdc, -1.0f, 1.0f) * inverse;
        Vector4 far = new Vector4(xNdc, yNdc, 1.0f, 1.0f) * inverse;
        Vector3 a = near.Xyz / near.W;
        Vector3 b = far.Xyz / far.W;

        // Intersecția dreptei a-b cu planul z = planeZ. (În ortografic, dreapta este paralelă cu axa z,
        // deci x și y sunt cele ale punctului din NDC adus în lume.)
        Vector3 direction = b - a;
        if (MathF.Abs(direction.Z) < 1e-6f)
        {
            return a.Xy;
        }
        float t = (planeZ - a.Z) / direction.Z;
        Vector3 hit = a + t * direction;
        return hit.Xy;
    }

    /// <summary>Tasta R: obiectele revin la transformările inițiale, camera la starea inițială.</summary>
    private void ResetScene()
    {
        for (int i = 0; i < _scene.Count; i++)
        {
            _scene[i].Transform = _initialTransforms[i].Clone();
        }
        _camera.Reset();
        _pivot = null;
        _orbitAngle = 0.0f;
    }

    /// <summary>
    /// Contur / plin. Dacă Visual Studio semnalează o eroare la primul parametru,
    /// folosiți aici tipul acceptat de versiunea voastră (vezi laboratorul 2, Problema 3):
    /// TriangleFace.FrontAndBack sau MaterialFace.FrontAndBack.
    /// </summary>
    private static void SetWireframe(bool wireframe)
    {
        GL.PolygonMode(TriangleFace.FrontAndBack, wireframe ? PolygonMode.Line : PolygonMode.Fill);
    }
}
