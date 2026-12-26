#version 450
#include "common.glsl"
#include "pass.glsl"
#include "shadow.glsl"
#include "models.glsl"

// Mapa cieni modeli: pass.step mówi która.
void main() {
    ModelVertex vertex = vertices[gl_VertexIndex];
    ModelInstance model = instances[gl_InstanceIndex];
    vec3 p = model.place
        + turned(model.rotation, swivelled(model, vertex.point))
            * model.scale;
    vec3 spot = onModelShadow(
        pass.step, p, scene.bodies[scene.bodyCount - 1].toStar);
    // Wieża wystająca poza kulę mapy też rzuca cień do jej wnętrza.
    gl_Position = vec4(spot.xy, clamp(spot.z, 0.0, 1.0), 1.0);
}
