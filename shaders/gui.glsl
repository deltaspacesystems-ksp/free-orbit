// Trójkąty z Dear ImGui. Push jak GuiPush w Renderer.cs, a polecenie jak
// GuiCommand w Gui.cs i Command w gui.cpp.

const int ATLAS = 0;    // litery i jednolite wypełnienie
const int SHADE = 1;    // prostokąt, który gaśnie ku krawędziom
const int BALL = 2;     // sztuczny horyzont; paint to obrót statku

layout(push_constant) uniform Push {
    vec4 clip;
    vec4 paint;
    uint first;
    uint count;
    uint vertices;
    int kind;
    vec2 screen;
} push;

// Wierzchołek ma 20 bajtów: miejsce, miejsce w atlasie i kolor.
const uint VERTEX = 5;
layout(set = 0, binding = 13, std430) readonly buffer Vertices {
    uint vertices[];
};
layout(set = 0, binding = 14, std430) readonly buffer Indices {
    uint indices[];     // po dwa na liczbę
};
