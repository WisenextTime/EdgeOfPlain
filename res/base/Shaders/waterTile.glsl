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

    // Pixel-quantized calm dual-direction ripples for crisp RTS readability.
    vec2 px = floor(v_worldPos);
    float waveA = sin((px.x * 0.12 + px.y * 0.06) + u_time * 1.15);
    float waveB = cos((px.x * -0.07 + px.y * 0.14) - u_time * 0.85);
    float wave = waveA * 0.55 + waveB * 0.45;

    float glint = smoothstep(0.76, 0.96, wave);
    float shade = wave * 0.032;

    // Gentle macro depth pulse.
    vec2 tilePos = px / 32.0;
    float depth = sin(tilePos.x * 0.42 - tilePos.y * 0.29 + u_time * 0.22) * 0.025;

    vec3 color = base.rgb * (1.0 + shade + depth) + vec3(0.055, 0.095, 0.115) * glint;
    fragColor = vec4(clamp(color, 0.0, 1.0), base.a);
}
