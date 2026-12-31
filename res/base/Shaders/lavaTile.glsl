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

    // Mask warm molten fissures while keeping dark basalt crust stable and readable.
    float heat = clamp((base.r - base.b * 1.15 - 0.12) * 2.2, 0.0, 1.0);
    vec2 px = floor(v_worldPos);

    float flowA = sin(px.x * 0.11 + px.y * 0.07 - u_time * 0.9);
    float flowB = cos(px.x * 0.05 - px.y * 0.13 + u_time * 0.65);
    float pulse = 0.5 + 0.5 * (flowA * 0.6 + flowB * 0.4);

    vec3 glowColor = mix(vec3(0.75, 0.18, 0.03), vec3(1.0, 0.72, 0.22), pulse);
    float glowStrength = heat * (0.10 + pulse * 0.18);

    vec3 color = base.rgb * (1.0 - heat * 0.04) + glowColor * glowStrength;
    fragColor = vec4(clamp(color, 0.0, 1.0), base.a);
}
