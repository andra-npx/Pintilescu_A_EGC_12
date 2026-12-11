using OpenTK.Mathematics;

namespace Egc;

/// <summary>
/// Poziția, rotația și scalarea unui obiect din scenă. Din ele se construiește matricea model,
/// care duce vârfurile obiectului din object space în world space (secțiunea 5).
/// </summary>
public class Transform2D
{
    public Vector2 Position = Vector2.Zero;   // translația, în unități de lume
    public float Rotation = 0.0f;             // unghiul, în GRADE, pozitiv = sens trigonometric
    public Vector2 Scale = Vector2.One;       // factorii de scalare pe x și pe y
    public float Depth = 0.0f;                // coordonata z; contează doar în perspectivă (secțiunea 7.2)

    // T1: dacă translația ar fi aplicată ÎNAINTEA rotației (și a scalării), forma ar fi mutată întâi
    // în Position, iar rotația (și scalarea) se fac tot față de ORIGINEA lumii, nu față de centrul formei:
    // obiectul ar descrie un arc de cerc în jurul originii (și ar fi îndepărtat / apropiat de ea la scalare),
    // în loc să se rotească pe loc. Cu ordinea S → R → T, forma se rotește și se scalează cât timp are
    // încă centrul în origine, apoi este mutată la locul ei.
    public Matrix4 ModelMatrix =>
        Matrix4.CreateScale(Scale.X, Scale.Y, 1.0f)
      * Matrix4.CreateRotationZ(MathHelper.DegreesToRadians(Rotation))   // grade -> radiani
      * Matrix4.CreateTranslation(Position.X, Position.Y, Depth);

    /// <summary>O copie independentă (folosită pentru readucerea scenei în starea inițială).</summary>
    public Transform2D Clone() => (Transform2D)MemberwiseClone();
}
