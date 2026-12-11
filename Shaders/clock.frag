#version 330 core

// Tema, varianta A: ceasul analogic, desenat in intregime de acest fragment shader, pe un singur dreptunghi.
// C# trimite doar valori: unghiurile acelor (calculate din timpul de joc) si culorile temei (zi / noapte).
// In afara cadranului alfa este 0 (materialul este transparent).

in vec3 vColor;
in vec2 vUV;

uniform bool uShowUV;          // tasta U: afiseaza coordonatele UV

uniform float uHourAngle;      // unghiul acului orar, in grade, de la ora 12, in sensul acelor
uniform float uMinuteAngle;    // la fel, minutarul
uniform float uSecondAngle;    // la fel, secundarul (sare o data pe secunda)

uniform vec3 uFace;            // culoarea cadranului
uniform vec3 uRim;             // culoarea ramei
uniform vec3 uTick;            // culoarea gradatiilor
uniform vec3 uHand;            // culoarea orarului si a minutarului
uniform vec3 uSecondColor;     // culoarea secundarului si a butonului din centru
uniform float uNight;          // 0 = zi, 1 = noapte (tranzitie lina)

uniform float uRimWidth;       // grosimea ramei (reglabil)
uniform float uHandWidth;      // grosimea minutarului (reglabil)
uniform float uTickLength;     // lungimea gradatiilor, ca multiplicator (reglabil)

out vec4 FragColor;

const float PI = 3.14159265;
const float OUTER = 0.96;      // raza exterioara a ceasului (panoul merge de la -1 la 1)

// Cat din pixel apartine formei: 1 in interior (d < 0), 0 in exterior, margine de ~1 pixel.
float coverage(float d, float aa)
{
    return 1.0 - smoothstep(-aa, aa, d);
}

// Distanta de la punctul p la segmentul [a, b].
float sdSegment(vec2 p, vec2 a, vec2 b)
{
    vec2 pa = p - a;
    vec2 ba = b - a;
    float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
    return length(pa - ba * h);
}

// Distanta cu semn pana la un dreptunghi centrat in origine, cu semilaturile h.
float sdBox(vec2 p, vec2 h)
{
    vec2 q = abs(p) - h;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
}

// Directia unui ac cu unghiul dat (grade, de la ora 12, in sensul acelor).
vec2 handDir(float degrees)
{
    float a = radians(degrees);
    return vec2(sin(a), cos(a));
}

// Un ac: segment de la coada (in spate) pana la varf, cu grosimea data.
float hand(vec2 p, float degrees, float tail, float len, float halfWidth, float aa)
{
    vec2 dir = handDir(degrees);
    return coverage(sdSegment(p, -tail * dir, len * dir) - halfWidth, aa);
}

void main()
{
    if (uShowUV)
    {
        FragColor = vec4(vUV, 0.0, 1.0);
        return;
    }

    vec2 p = vUV * 2.0 - 1.0;              // (0, 0) in centru, y in sus
    float aa = max(fwidth(p.x), fwidth(p.y));   // cat inseamna un pixel in unitatile lui p
    float r = length(p);

    // --- Cadranul si rama -------------------------------------------------------------------
    float inner = OUTER - uRimWidth;
    float dial = coverage(r - OUTER, aa);       // tot ceasul (rama + cadran)
    float face = coverage(r - inner, aa);       // doar cadranul

    vec3 color = uFace * (1.0 - 0.10 * r * r);              // cadran usor mai inchis spre margine
    color += uNight * 0.05 * (1.0 - r);                     // noaptea: o mica lumina in centru
    color = mix(uRim * (0.85 + 0.3 * p.y), color, face);   // rama, putin luminata de sus

    // --- Gradatiile: 60, cele 12 ale orelor mai lungi si mai groase ---------------------------
    float angle = atan(p.x, p.y);                          // de la ora 12, in sensul acelor
    if (angle < 0.0) angle += 2.0 * PI;
    float segment = 2.0 * PI / 60.0;
    float index = floor(angle / segment + 0.5);            // gradatia cea mai apropiata
    float da = angle - index * segment;                    // unghiul fata de ea, in [-seg/2, seg/2]
    vec2 local = vec2(r * sin(da), r * cos(da));           // x = lateral, y = pe raza gradatiei

    bool major = mod(index, 5.0) < 0.5;                    // fiecare a 5-a (index 60 = 0 trece prin mod)
    float length1 = (major ? 0.12 : 0.06) * uTickLength;
    float half1 = major ? 0.014 : 0.006;
    float tickEnd = inner - 0.04;
    float tick = coverage(sdBox(local - vec2(0.0, tickEnd - length1 * 0.5), vec2(half1, length1 * 0.5)), aa);
    color = mix(color, uTick, tick * face);

    // --- Acele ---------------------------------------------------------------------------------
    float hourHand = hand(p, uHourAngle, 0.06, 0.50, uHandWidth * 1.5, aa);
    float minuteHand = hand(p, uMinuteAngle, 0.08, 0.76, uHandWidth, aa);
    float secondHand = hand(p, uSecondAngle, 0.16, 0.84, uHandWidth * 0.35, aa);
    float hub = coverage(r - 0.045, aa);

    color = mix(color, uHand, hourHand);
    color = mix(color, uHand, minuteHand);
    color = mix(color, uSecondColor, secondHand);
    color = mix(color, uSecondColor, hub);

    FragColor = vec4(color * vColor, dial);
}
