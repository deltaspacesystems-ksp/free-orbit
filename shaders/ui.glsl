// Kształty interfejsu, jak Shape w Interface/Shape.cs. Wymiary w pikselach
// od lewego górnego rogu, kolory liniowe.

const int GLYPH = 0;    // znak: a pierwszy odcinek, b ile ich, c wysokość
const int BOX = 1;      // prostokąt: a promień rogów
const int ARC = 2;      // łuk: a początek, b koniec (od góry), c grubość
const int BALL = 3;     // sztuczny horyzont: edge to obrót statku

struct Shape {
    vec4 place;         // x, y, szerokość, wysokość
    vec4 color;
    // Znak: x pół grubości linii (0 = wypełniony kontur), y cień.
    // Prostokąt: ile koloru zostaje po lewej, prawej, u góry i u dołu.
    // Kula: obrót.
    vec4 edge;
    int kind;
    float a;
    float b;
    float c;
};

layout(set = 0, binding = 13, std430) readonly buffer Shapes {
    Shape shapes[];
};
layout(set = 0, binding = 14, std430) readonly buffer Strokes {
    vec4 strokes[];     // początek i koniec, w wysokościach wielkiej litery
};
