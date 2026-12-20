namespace Wanderer.View3D;

/// <summary>
/// The 3D map's shaders, all for Godot's Compatibility renderer (the game's): one painted-light shader for land,
/// trees and buildings, the water, the mist, and the 2D pass over the finished picture.
/// </summary>
internal static class Shaders3D
{
    /// <summary>
    /// Land, trees and buildings: vertex colour, a soft light ramp whose shadow side goes cool violet and whose
    /// edge warms (painted light, not grey darkening), sky and ground ambient, drifting cloud shadows, wind sway
    /// (UV.x) and night glow (UV.y).
    /// </summary>
    public const string Lit = @"
shader_type spatial;
render_mode cull_back, specular_disabled, ambient_light_disabled;

uniform vec3 sh_tint : source_color = vec3(0.50, 0.53, 0.74);
uniform vec3 term_tint : source_color = vec3(1.06, 0.90, 0.80);
uniform vec3 sky_amb : source_color = vec3(0.66, 0.74, 0.86);
uniform vec3 gnd_amb : source_color = vec3(0.50, 0.44, 0.36);
uniform float amb_k = 0.34;
uniform float cloud_k = 0.22;
uniform float wind = 1.0;
uniform float glow = 0.0;
uniform vec3 glow_col : source_color = vec3(1.0, 0.70, 0.35);
uniform float sun_elev = 0.5;
// Walking: what stands between the camera (cut_a) and you (cut_b) thins away, so the woods never hide you.
uniform bool cut = false;
uniform vec3 cut_a = vec3(0.0);
uniform vec3 cut_b = vec3(0.0);
uniform float cut_r = 2.6;
// Roads and streets (a material of their own with road = true): UV is (metres across from the middle, metres along)
// and COLOR the land's own colour under the road's edge, which the worn dirt frays into. cobble: paved, for towns.
// road_world: the pattern laid by world position instead (a town's street squares), UV.x then the land's share (0-1).
uniform bool road = false;
uniform bool cobble = false;
uniform bool road_world = false;
uniform float road_half = 2.0;
uniform vec3 dirt_a : source_color = vec3(0.62, 0.53, 0.40);
uniform vec3 dirt_b : source_color = vec3(0.72, 0.63, 0.48);
uniform vec3 rut_col : source_color = vec3(0.47, 0.39, 0.29);
uniform vec3 stone_a : source_color = vec3(0.56, 0.55, 0.52);
uniform vec3 stone_b : source_color = vec3(0.70, 0.67, 0.61);
uniform vec3 grout_col : source_color = vec3(0.33, 0.31, 0.27);
// Weather on what faces the sky (the place's walk-in view sets these; 0 elsewhere): wet darkens it, with puddles
// in the hollows of streets; snow lies on it in drifts.
uniform float wet = 0.0;
uniform float snow = 0.0;

varying vec3 wpos;
varying float horizon;
varying vec3 wn;
varying float glowv;
varying vec2 ruv;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() {
    vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    ruv = UV;
    float sway = road ? 0.0 : UV.x;
    if (sway > 0.0) {
        float gust = 0.5 + 0.5 * sin(TIME * 0.7 + w.x * 0.013 + w.z * 0.009);
        float s = sin(TIME * 2.1 + w.x * 0.21 + w.z * 0.17) * (0.35 + 0.65 * gust);
        vec3 push = vec3(s, 0.0, s * 0.6) * sway * wind * 0.35;
        VERTEX += (inverse(MODEL_MATRIX) * vec4(push, 0.0)).xyz;
        w += push;
    }
    wpos = w;
    wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    glowv = road ? 0.0 : UV.y;
    // Baked land horizon toward the sun (alpha 1 = open sky): the land's own shadow, any hour.
    horizon = 1.0 - COLOR.a;
}

float bayer4(vec2 p) {
    ivec2 q = ivec2(mod(p, 4.0));
    int i = q.x + q.y * 4;
    int m[16] = int[](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);
    return (float(m[i]) + 0.5) / 16.0;
}

vec2 hash2(vec2 p) { return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453); }

// Worn earth: two tones in drifts, small stones bedded in it, wheel ruts, a grassy crown between them, frayed edges.
vec3 dirt_road(vec2 uv, vec3 land) {
    float a = uv.x, s = uv.y;
    vec2 w = vec2(a, s);
    float drift = vnoise(w * vec2(1.3, 0.35)) * 0.6 + vnoise(w * 4.0) * 0.4;
    vec3 c = mix(dirt_a, dirt_b, smoothstep(0.25, 0.8, drift));
    // Wheel ruts, a little wandering.
    float wander = (vnoise(vec2(s * 0.15, 3.0)) - 0.5) * 0.25;
    float rut = 1.0 - smoothstep(0.07, 0.26, abs(abs(a + wander) - 0.72));
    rut *= 0.6 + 0.4 * vnoise(vec2(s * 0.8, 9.0));
    c = mix(c, rut_col, rut * 0.75);
    // Puddle-dark hollows in the ruts here and there.
    c *= 1.0 - rut * smoothstep(0.72, 0.9, vnoise(vec2(s * 0.3, a * 2.0 + 5.0))) * 0.25;
    // Pebbles: one stone a cell, some cells bare.
    vec2 g = w * vec2(3.2, 3.2);
    vec2 cell = floor(g), f = fract(g);
    vec2 r = hash2(cell);
    float d = length(f - (0.2 + 0.6 * r));
    float size = 0.09 + 0.12 * hash(cell + 3.1);
    float peb = (1.0 - smoothstep(size * 0.7, size, d)) * step(0.45, hash(cell + 7.7));
    vec3 pc = mix(stone_a, stone_b, hash(cell + 1.3));
    pc *= 0.85 + 0.3 * clamp((f.y - r.y) * 3.0 + 0.5, 0.0, 1.0);
    c = mix(c, pc, peb * (1.0 - rut * 0.6));
    // The crown between the ruts: thin grass where wheels and feet go least.
    float crown = (1.0 - smoothstep(0.15, 0.42, abs(a + wander))) * smoothstep(0.55, 0.75, vnoise(w * vec2(6.0, 2.0)));
    c = mix(c, land * 0.9, crown * 0.7);
    // The edge frays into the land.
    float e = abs(a) + (vnoise(vec2(s * 0.6, a * 0.5)) - 0.5) * 0.9 + (vnoise(vec2(s * 3.0, 1.0)) - 0.5) * 0.3;
    float edge = smoothstep(road_half - 0.6, road_half + 0.7, e);
    return mix(c, land, edge);
}

// Trodden earth by the square (a town's lanes): the drifts and pebbles of the road, no ruts or edges.
vec3 dirt_patch(vec2 w) {
    float drift = vnoise(w * 0.7) * 0.6 + vnoise(w * 4.0) * 0.4;
    vec3 c = mix(dirt_a, dirt_b, smoothstep(0.25, 0.8, drift));
    vec2 g = w * 3.2;
    vec2 cell = floor(g), f = fract(g);
    vec2 r = hash2(cell);
    float d = length(f - (0.2 + 0.6 * r));
    float size = 0.09 + 0.12 * hash(cell + 3.1);
    float peb = (1.0 - smoothstep(size * 0.7, size, d)) * step(0.5, hash(cell + 7.7));
    return mix(c, mix(stone_a, stone_b, hash(cell + 1.3)), peb);
}

// Paving: stones in staggered courses, each its own shade, a little domed, with dark grout between.
vec3 paved(vec2 p, vec3 land, float share) {
    vec2 sz = vec2(0.55, 0.38);
    float row = floor(p.y / sz.y);
    vec2 q = vec2(p.x / sz.x + (mod(row, 2.0) * 0.5) + hash(vec2(row, 1.0)) * 0.3, p.y / sz.y);
    vec2 cell = floor(q), f = fract(q);
    float h = hash(cell);
    vec3 c = mix(stone_a, stone_b, h) * (0.92 + 0.12 * vnoise(p * 5.0));
    vec2 e = min(f, 1.0 - f) * sz;
    float edge = min(e.x, e.y);
    float grout = 1.0 - smoothstep(0.015, 0.045, edge);
    c *= 0.9 + 0.18 * smoothstep(0.0, 0.12, edge);
    // Worn and mossy here and there.
    c = mix(c, c * vec3(0.8, 0.9, 0.7), smoothstep(0.7, 0.95, vnoise(p * 0.7)) * 0.5);
    c = mix(c, grout_col, grout);
    // Stones gone missing, earth showing.
    c = mix(c, mix(dirt_a, dirt_b, vnoise(p * 3.0)), step(0.93, hash(cell + 9.0)) * (1.0 - grout));
    return mix(c, land, share);
}

void fragment() {
    if (cut) {
        vec3 ab = cut_b - cut_a;
        float t = clamp(dot(wpos - cut_a, ab) / max(dot(ab, ab), 0.0001), 0.0, 1.0);
        float d = distance(wpos, cut_a + ab * t);
        // A cone opening toward you, closed just in front of you (what is behind you stays).
        float r = cut_r * mix(0.45, 1.0, t);
        float keep = max(smoothstep(r * 0.55, r, d), smoothstep(0.93, 1.0, t));
        if (keep < bayer4(FRAGCOORD.xy))
            discard;
    }
    // Vertex colours are written in sRGB; light works in linear.
    vec3 base = COLOR.rgb;
    if (road) {
        if (road_world)
            base = cobble ? paved(wpos.xz, COLOR.rgb, ruv.x) : mix(dirt_patch(wpos.xz), COLOR.rgb, ruv.x);
        else
            base = cobble ? paved(vec2(ruv.x, ruv.y), COLOR.rgb, smoothstep(road_half - 0.3, road_half + 0.6, abs(ruv.x))) : dirt_road(ruv, COLOR.rgb);
    }
    if (wet > 0.0 || snow > 0.0) {
        float upf = smoothstep(0.55, 0.92, wn.y);
        if (snow > 0.0) {
            float sn = vnoise(wpos.xz * 1.3) * 0.6 + vnoise(wpos.xz * 5.0) * 0.4;
            base = mix(base, vec3(0.92, 0.94, 0.97), upf * smoothstep(1.0 - snow, 1.15 - snow, sn));
        }
        if (wet > 0.0) {
            float pud = smoothstep(0.6, 0.8, vnoise(wpos.xz * 0.45 + 3.0)) * (road ? 1.0 : 0.45);
            base *= 1.0 - wet * upf * (0.2 + 0.3 * pud);
        }
    }
    vec3 col = pow(max(base, vec3(0.0)), vec3(2.2));
    float c = vnoise(wpos.xz * 0.0022 + TIME * vec2(0.010, 0.004)) * 0.65 + vnoise(wpos.xz * 0.0051 - TIME * vec2(0.004, 0.007)) * 0.35;
    c = smoothstep(0.52, 0.78, c) * cloud_k;
    col *= mix(vec3(1.0), vec3(0.70, 0.74, 0.92), c);
    ALBEDO = col;
    float h = wn.y * 0.5 + 0.5;
    // Glow in the thing's own colour (jade herbs glow jade), warmed toward lamplight.
    vec3 gc = mix(glow_col, min(col * 2.2, vec3(1.0)), 0.6);
    EMISSION = col * mix(gnd_amb, sky_amb, h) * amb_k + gc * glowv * glow;
}

void light() {
    float ndl = dot(NORMAL, LIGHT);
    float lit = smoothstep(-0.30, 0.75, ndl) * ATTENUATION;
    lit *= smoothstep(horizon - 0.012, horizon + 0.03, sun_elev);
    float term = 1.0 - abs(lit * 2.0 - 1.0);
    vec3 ramp = mix(sh_tint, vec3(1.0), lit) * mix(vec3(1.0), term_tint, term * 0.55);
    DIFFUSE_LIGHT += ramp * LIGHT_COLOR / PI;
}
";

    /// <summary>
    /// Water: depth from a baked shore map (R: 0 at the shore, 1 out deep), shallow to deep colour, foam lines that
    /// breathe along the coast, a sky sheen at grazing angles and sun glints on the facets.
    /// </summary>
    public const string Water = @"
shader_type spatial;
render_mode cull_back, specular_disabled, ambient_light_disabled, unshaded, blend_mix, depth_draw_opaque;

uniform sampler2D shore : filter_linear, repeat_disable;
uniform vec4 region = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec3 shallow : source_color = vec3(0.31, 0.60, 0.57);
uniform vec3 deep : source_color = vec3(0.09, 0.23, 0.31);
uniform vec3 foam : source_color = vec3(0.93, 0.91, 0.85);
uniform vec3 sky : source_color = vec3(0.81, 0.88, 0.90);
uniform float light_k = 1.0;
uniform vec3 sun_dir = vec3(0.3, 0.8, 0.4);

varying vec3 wpos;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float w = sin(TIME * 0.9 + wpos.x * 0.05) * 0.25 + sin(TIME * 1.3 + wpos.z * 0.07) * 0.2;
    VERTEX.y += w;
}

void fragment() {
    vec2 uv = (wpos.xz - region.xy) / region.zw;
    float d = texture(shore, uv).r;
    vec3 col = mix(shallow, deep, smoothstep(0.0, 0.7, d));
    // Foam: a ring hugging the shore and thin lines breathing out from it.
    float n = vnoise(wpos.xz * 0.05 + TIME * 0.05);
    float edge = 1.0 - smoothstep(0.015, 0.06 + n * 0.03, d);
    float lines = smoothstep(0.82, 0.95, sin(d * 90.0 - TIME * 1.4 + n * 3.0)) * (1.0 - smoothstep(0.05, 0.22, d));
    col = mix(col, foam, clamp(edge * 0.9 + lines * 0.55, 0.0, 1.0));
    vec3 nrm = normalize(vec3(vnoise(wpos.xz * 0.08 + TIME * 0.3) - 0.5, 3.0, vnoise(wpos.zx * 0.08 - TIME * 0.25) - 0.5));
    vec3 v = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
    float fres = pow(1.0 - clamp(dot(nrm, v), 0.0, 1.0), 4.0);
    col = mix(col, sky, fres * 0.55);
    float g = pow(max(dot(reflect(-v, nrm), normalize(sun_dir)), 0.0), 220.0);
    col += vec3(1.0, 0.95, 0.85) * step(0.4, g) * 0.6 * light_k;
    ALBEDO = col * light_k;
    ALPHA = mix(0.55, 0.97, smoothstep(0.0, 0.25, d));
}
";

    /// <summary>A mist band: torn soft wisps drifting, fading at its edges and as the camera comes close.</summary>
    public const string Mist = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 mist_col : source_color = vec4(0.94, 0.95, 0.95, 1.0);
uniform float strength = 0.6;
uniform float scale = 0.004;

varying vec3 wpos;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
    vec2 p = wpos.xz * scale;
    float n = vnoise(p + TIME * vec2(0.010, 0.003)) * 0.55 + vnoise(p * 2.3 - TIME * vec2(0.006, 0.008)) * 0.3 + vnoise(p * 5.1) * 0.15;
    float band = smoothstep(0.42, 0.72, n);
    float edge = smoothstep(0.0, 0.2, UV.x) * smoothstep(1.0, 0.8, UV.x) * smoothstep(0.0, 0.2, UV.y) * smoothstep(1.0, 0.8, UV.y);
    float a = band * edge * strength;
    a *= smoothstep(40.0, 260.0, -VERTEX.z);
    ALBEDO = mist_col.rgb;
    ALPHA = a;
}
";

    /// <summary>
    /// The pass over the finished picture: tilt-shift blur at the top and bottom (the diorama look), a warm paper
    /// grade, grain, a soft vignette, and a dither so fog and sky do not band.
    /// </summary>
    public const string Post = @"
shader_type canvas_item;

uniform float tilt = 1.0;
uniform float grain = 0.035;
uniform float vignette = 0.32;
uniform vec3 paper : source_color = vec3(0.96, 0.92, 0.84);
uniform float paper_k = 0.08;

float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void fragment() {
    vec2 uv = UV;
    float b = (smoothstep(0.22, 0.0, uv.y) * 0.7 + smoothstep(0.82, 1.0, uv.y) * 0.7) * tilt;
    vec4 c = texture(TEXTURE, uv);
    if (b > 0.02) {
        vec2 px = TEXTURE_PIXEL_SIZE * b * 2.5;
        vec4 s = c;
        s += texture(TEXTURE, uv + vec2(px.x, 0.0));
        s += texture(TEXTURE, uv - vec2(px.x, 0.0));
        s += texture(TEXTURE, uv + vec2(0.0, px.y));
        s += texture(TEXTURE, uv - vec2(0.0, px.y));
        s += texture(TEXTURE, uv + px * 0.7);
        s += texture(TEXTURE, uv - px * 0.7);
        s += texture(TEXTURE, uv + vec2(px.x, -px.y) * 0.7);
        s += texture(TEXTURE, uv + vec2(-px.x, px.y) * 0.7);
        c = s / 9.0;
    }
    vec3 col = c.rgb;
    col = mix(col, col * paper * 1.04, paper_k);
    vec2 d = uv - 0.5;
    col *= 1.0 - vignette * smoothstep(0.25, 0.75, dot(d, d) * 2.0);
    float g = hash(uv * 1013.0 + fract(TIME) * 17.0) - 0.5;
    col += g * grain;
    col += (hash(FRAGCOORD.xy) - 0.5) / 255.0;
    COLOR = vec4(col, 1.0);
}
";
}
