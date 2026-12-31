#version 330 core

//VERT

layout (location = 0) in vec2 position;
layout (location = 1) in vec4 color;
layout (location = 8) in vec2 texCoord;

uniform vec2 u_cameraPosition;
uniform vec2 u_cameraSize;
uniform float u_cameraRotation;

out vec2 v_texCoord;
out vec2 v_worldPos;
flat out vec2 v_tileOrigin;

void main()
{
    v_texCoord = texCoord;
    v_tileOrigin = texCoord;
    v_worldPos = position;

    vec2 local = position - u_cameraPosition;
    float c = cos(-u_cameraRotation);
    float s = sin(-u_cameraRotation);
    local = vec2(c * local.x - s * local.y, s * local.x + c * local.y);

    vec2 ndc = local / (u_cameraSize * 0.5);
    gl_Position = vec4(ndc.x, -ndc.y, 0.0, 1.0);
}

//FRAG

uniform sampler2D u_texture;
uniform float u_zoom;
uniform float u_time;

in vec2 v_texCoord;
in vec2 v_worldPos;
flat in vec2 v_tileOrigin;

out vec4 fragColor;

void main()
{
    vec2 tileSize = vec2(fwidth(v_texCoord.x), fwidth(v_texCoord.y)) * 32.0 * u_zoom;
    vec2 halfTexel = 0.5 / vec2(textureSize(u_texture, 0));
    vec2 local = clamp(v_texCoord - v_tileOrigin, halfTexel,
                       max(tileSize - halfTexel, halfTexel));
    vec4 base = texture(u_texture, v_tileOrigin + local);
    if (base.a <= 0.001)
        discard;

    // Match terrainTile.glsl macro world variation on dry shore pixels so land lips blend seamlessly.
    vec2 tilePos = floor(v_worldPos) / 32.0;
    float macroA = sin(tilePos.x * 0.58 + tilePos.y * 0.37);
    float macroB = cos(tilePos.x * 0.31 - tilePos.y * 0.63 + 1.4);
    float macro = (macroA * 0.6 + macroB * 0.4);
    float valueShift = 1.0 + macro * 0.032;
    vec3 tempShift = mix(vec3(0.992, 0.998, 1.008), vec3(1.008, 1.002, 0.990), macro * 0.5 + 0.5);
    vec3 matchedRgb = base.rgb * valueShift * tempShift;

    // Identify pale cyan/white foam pixels so land rims stay steady and match adjacent ground tiles.
    float lum = dot(base.rgb, vec3(0.299, 0.587, 0.114));
    float cyanBias = clamp((base.b - base.r) * 3.0 + 0.35, 0.0, 1.0);
    float isFoam = smoothstep(0.56, 0.78, lum) * cyanBias;

    vec2 px = floor(v_worldPos);
    float tide = sin((px.x * 0.14 + px.y * 0.14) - u_time * 1.4) * 0.5 + 0.5;
    float alphaMod = mix(1.0, 0.72 + tide * 0.32, isFoam);
    vec3 foamColor = base.rgb + vec3(0.05, 0.08, 0.09) * (tide - 0.3);
    vec3 color = mix(matchedRgb, foamColor, isFoam);

    fragColor = vec4(clamp(color, 0.0, 1.0), clamp(base.a * alphaMod, 0.0, 1.0));
}
