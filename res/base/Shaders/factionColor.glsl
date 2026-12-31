#version 120

//FRAG

uniform sampler2D u_texture;

void main()
{
    vec4 texel = texture2D(u_texture, gl_TexCoord[0].xy);
    vec3 color = texel.rgb;

    if (abs(texel.r - texel.b) < 0.002 && texel.r > texel.g + 0.002)
    {
        color = gl_Color.rgb * (texel.r - texel.g) + vec3(texel.g);
    }

    gl_FragColor = vec4(color, texel.a * gl_Color.a);
}
