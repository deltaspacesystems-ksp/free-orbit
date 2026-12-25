#version 450
#include "common.glsl"

layout(push_constant) uniform Push {
    vec4 color;
    vec2 screen;
    float width;
} push;
layout(location = 0) in vec3 position;      // względem kamery, m
layout(location = 1) in float alpha;
layout(location = 2) noperspective in float across;
layout(location = 0) out vec4 outColor;

const float BEHIND_BODY = 0.08;     // krycie linii zasłoniętej przez ciało

void main() {
    float toPoint = length(position);
    vec3 ray = position / toPoint;
    bool hidden = false;
    for (int i = 0; i < scene.bodyCount; i++) {
        float entry, leave;
        hidden = hidden
            || (hitSphere(scene.bodies[i], 0.0, ray, entry, leave)
                && entry > 0.0 && entry < toPoint);
    }
    float visible = hidden ? BEHIND_BODY : 1.0;
    float covered = clamp(push.width * 0.5 + 0.5 - abs(across), 0.0, 1.0);
    outColor =
        vec4(push.color.rgb, push.color.a * alpha * visible * covered);
}
