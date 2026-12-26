// Wąskie przejście z gry do Dear ImGui. Gra jest w C#, więc widzi tylko te
// kilka funkcji w C; każda ma odpowiednik w Interface/Gui.cs.
//
// Kompiluje się razem z ImGui w jedną bibliotekę: statyczną dla wersji
// wydanej i zwykłą dla Debug. Rysowanie to tylko listy trójkątów, które
// renderer kładzie na obraz w gui.vert i gui.frag.
#include "imgui.h"

#include <stdint.h>
#include <string.h>

#ifdef _WIN32
#define EXPORT extern "C" __declspec(dllexport)
#else
#define EXPORT extern "C" __attribute__((visibility("default")))
#endif

namespace {

// Rodzaj wypełnienia, jak stałe w gui.glsl.
enum Kind { Atlas, Shade, Ball };

struct Paint {
    int kind;
    float value[4];
};

// Jak GuiCommand w Gui.cs i blok Push w gui.glsl.
struct Command {
    float clip[4];      // lewo, góra, prawo, dół; piksele
    float paint[4];
    uint32_t first;     // pierwszy indeks
    uint32_t count;
    uint32_t vertices;  // numer pierwszego wierzchołka tej listy
    int32_t kind;
};

const ImTextureID AtlasTexture = 1;
const ImTextureID FirstPaint = 2;
const int MaxPaints = 64;

Paint paints[MaxPaints];
int paintCount = 0;
bool inFrame = false;
uint64_t heldKeys = 0;

// Kolejność jak bity w Gui.Frame.
const ImGuiKey Keys[] = {
    ImGuiKey_LeftArrow, ImGuiKey_RightArrow, ImGuiKey_UpArrow,
    ImGuiKey_DownArrow, ImGuiKey_Home, ImGuiKey_End, ImGuiKey_Delete,
    ImGuiKey_Backspace, ImGuiKey_Enter, ImGuiKey_Escape, ImGuiKey_Tab,
    ImGuiKey_A, ImGuiKey_C, ImGuiKey_V, ImGuiKey_X, ImGuiKey_Z,
    ImGuiMod_Ctrl, ImGuiMod_Shift,
};

ImDrawList* Canvas() { return ImGui::GetWindowDrawList(); }

void CloseFrame() {
    if (!inFrame) return;
    ImGui::End();
    ImGui::EndFrame();
    inFrame = false;
}

// Prostokąt wypełniony wzorem liczonym w shaderze.
void Painted(
    int kind, const float* value, ImVec2 from, ImVec2 to, ImU32 color) {
    if (paintCount == MaxPaints) return;
    paints[paintCount].kind = kind;
    memcpy(paints[paintCount].value, value, 4 * sizeof(float));
    Canvas()->AddImage(
        ImTextureRef(FirstPaint + paintCount), from, to,
        ImVec2(0, 0), ImVec2(1, 1), color);
    paintCount++;
}

void CopyRect(const ImTextureData* atlas, uint8_t* target, ImTextureRect r) {
    for (int y = r.y; y < r.y + r.h; y++)
        memcpy(
            target + y * atlas->Width + r.x,
            atlas->Pixels + y * atlas->Width + r.x, r.w);
}

}  // namespace

EXPORT void gui_start() {
    ImGui::CreateContext();
    ImGuiIO& io = ImGui::GetIO();
    // Gracz nie ma czego zapisywać w plikach ImGui.
    io.IniFilename = nullptr;
    io.LogFilename = nullptr;
    io.BackendFlags |= ImGuiBackendFlags_RendererHasTextures
        | ImGuiBackendFlags_RendererHasVtxOffset;
}

// Zwraca 0, gdy nie da się wczytać pisma. side to bok atlasu liter, stały,
// bo atlas mieszka w buforze karty.
EXPORT int gui_add_font(const void* font, int length, int side) {
    ImFontAtlas* atlas = ImGui::GetIO().Fonts;
    atlas->TexDesiredFormat = ImTextureFormat_Alpha8;
    atlas->TexMinWidth = atlas->TexMaxWidth = side;
    atlas->TexMinHeight = atlas->TexMaxHeight = side;
    void* copy = ImGui::MemAlloc(length);
    memcpy(copy, font, length);
    return atlas->AddFontFromMemoryTTF(copy, length) != nullptr;
}

// Obowiązuje od następnej klatki.
EXPORT void gui_use_font(int number) {
    ImGuiIO& io = ImGui::GetIO();
    if (number >= 0 && number < io.Fonts->Fonts.Size)
        io.FontDefault = io.Fonts->Fonts[number];
}

EXPORT void gui_stop() {
    CloseFrame();
    for (ImTextureData* atlas : ImGui::GetPlatformIO().Textures) {
        atlas->SetTexID(ImTextureID_Invalid);
        atlas->SetStatus(ImTextureStatus_Destroyed);
    }
    ImGui::DestroyContext();
    heldKeys = 0;
}

EXPORT void gui_frame(
    float width, float height, float seconds,
    float x, float y, int pressed, int released, float wheel,
    uint64_t keys, const uint16_t* typed, int typedCount) {
    CloseFrame();
    ImGuiIO& io = ImGui::GetIO();
    io.DisplaySize = ImVec2(width, height);
    io.DeltaTime = seconds;
    io.AddMousePosEvent(x, y);
    if (pressed) io.AddMouseButtonEvent(0, true);
    if (released) io.AddMouseButtonEvent(0, false);
    if (wheel != 0) io.AddMouseWheelEvent(0, wheel);
    for (int i = 0; i < IM_ARRAYSIZE(Keys); i++)
        if ((keys ^ heldKeys) >> i & 1)
            io.AddKeyEvent(Keys[i], keys >> i & 1);
    heldKeys = keys;
    for (int i = 0; i < typedCount; i++)
        if (typed[i] >= ' ' && typed[i] != 127)
            io.AddInputCharacterUTF16(typed[i]);

    paintCount = 0;
    ImGui::NewFrame();
    inFrame = true;
    ImGui::SetNextWindowPos(ImVec2(0, 0));
    ImGui::SetNextWindowSize(io.DisplaySize);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(0, 0));
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.0f);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowMinSize, ImVec2(1, 1));
    ImGui::Begin(
        "ekran", nullptr,
        ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove
            | ImGuiWindowFlags_NoBackground | ImGuiWindowFlags_NoNav
            | ImGuiWindowFlags_NoScrollWithMouse
            | ImGuiWindowFlags_NoBringToFrontOnFocus);
    ImGui::PopStyleVar(3);
}

// Kończy klatkę i przepisuje trójkąty. Co się nie mieści, znika. Zwraca
// liczbę poleceń.
EXPORT int gui_draw(
    ImDrawVert* vertices, int maxVertices,
    ImDrawIdx* indices, int maxIndices,
    Command* commands, int maxCommands, uint8_t* atlasPixels) {
    if (!inFrame) return 0;
    ImGui::End();
    ImGui::Render();
    inFrame = false;
    const ImDrawData* data = ImGui::GetDrawData();
    // shortcut: gdy atlas się przepełni, ImGui układa go od nowa i jedna
    // klatka może mieć zepsute litery; dać dwa bufory, gdyby było to widać.
    for (ImTextureData* atlas : ImGui::GetPlatformIO().Textures) {
        if (atlas->Status == ImTextureStatus_WantCreate) {
            memcpy(
                atlasPixels, atlas->Pixels, atlas->Width * atlas->Height);
            atlas->SetTexID(AtlasTexture);
            atlas->SetStatus(ImTextureStatus_OK);
        } else if (atlas->Status == ImTextureStatus_WantUpdates) {
            for (const ImTextureRect& changed : atlas->Updates)
                CopyRect(atlas, atlasPixels, changed);
            atlas->SetStatus(ImTextureStatus_OK);
        } else if (atlas->Status == ImTextureStatus_WantDestroy) {
            atlas->SetTexID(ImTextureID_Invalid);
            atlas->SetStatus(ImTextureStatus_Destroyed);
        }
    }

    int usedVertices = 0, usedIndices = 0, used = 0;
    for (const ImDrawList* list : data->CmdLists) {
        if (usedVertices + list->VtxBuffer.Size > maxVertices
            || usedIndices + list->IdxBuffer.Size > maxIndices) break;
        memcpy(
            vertices + usedVertices, list->VtxBuffer.Data,
            list->VtxBuffer.size_in_bytes());
        memcpy(
            indices + usedIndices, list->IdxBuffer.Data,
            list->IdxBuffer.size_in_bytes());
        for (const ImDrawCmd& part : list->CmdBuffer) {
            if (used == maxCommands) return used;
            if (part.ElemCount == 0) continue;
            Command& command = commands[used++];
            memcpy(command.clip, &part.ClipRect, sizeof command.clip);
            ImTextureID texture = part.GetTexID();
            const Paint* paint = texture >= FirstPaint
                ? &paints[texture - FirstPaint] : nullptr;
            command.kind = paint ? paint->kind : Atlas;
            if (paint)
                memcpy(command.paint, paint->value, sizeof command.paint);
            command.first = usedIndices + part.IdxOffset;
            command.count = part.ElemCount;
            command.vertices = usedVertices + part.VtxOffset;
        }
        usedVertices += list->VtxBuffer.Size;
        usedIndices += list->IdxBuffer.Size;
    }
    return used;
}

EXPORT int gui_typing() { return ImGui::GetIO().WantTextInput; }

EXPORT int gui_knows(uint32_t letter) {
    ImGuiIO& io = ImGui::GetIO();
    ImFont* font = io.FontDefault ? io.FontDefault : io.Fonts->Fonts[0];
    return font->IsGlyphInFont((ImWchar)letter);
}

EXPORT void gui_box(
    float x, float y, float width, float height, ImU32 color, float round) {
    Canvas()->AddRectFilled(
        ImVec2(x, y), ImVec2(x + width, y + height), color, round);
}

EXPORT void gui_shade(
    float x, float y, float width, float height, ImU32 color,
    const float* kept) {
    Painted(
        Shade, kept, ImVec2(x, y), ImVec2(x + width, y + height), color);
}

EXPORT void gui_ball(
    float x, float y, float radius, const float* rotation) {
    // Piksel zapasu na wygładzony brzeg.
    float reach = radius + 1;
    Painted(
        Ball, rotation, ImVec2(x - reach, y - reach),
        ImVec2(x + reach, y + reach), IM_COL32_WHITE);
}

EXPORT void gui_dot(float x, float y, float radius, ImU32 color) {
    Canvas()->AddCircleFilled(ImVec2(x, y), radius, color);
}

EXPORT void gui_line(
    float x1, float y1, float x2, float y2, float thickness, ImU32 color) {
    Canvas()->AddLine(ImVec2(x1, y1), ImVec2(x2, y2), color, thickness);
}

// Kąty jak w ImGui: od osi X, zgodnie z ruchem wskazówek zegara.
EXPORT void gui_arc(
    float x, float y, float radius, float from, float to, float thickness,
    ImU32 color) {
    ImDrawList* canvas = Canvas();
    canvas->PathArcTo(ImVec2(x, y), radius, from, to, 48);
    canvas->PathStroke(color, thickness);
}

EXPORT float gui_measure(const char* text, int length, float size) {
    return ImGui::GetFont()->CalcTextSizeA(
        size, FLT_MAX, 0, text, text + length).x;
}

EXPORT void gui_text(
    float x, float y, float size, ImU32 color,
    const char* text, int length) {
    Canvas()->AddText(
        ImGui::GetFont(), size, ImVec2(x, y), color, text, text + length);
}

// Niewidoczny przycisk: 1 = pod wskaźnikiem, 2 = właśnie kliknięty.
EXPORT int gui_button(
    int id, float x, float y, float width, float height) {
    ImGui::SetCursorScreenPos(ImVec2(x, y));
    ImGui::PushID(id);
    bool clicked = ImGui::InvisibleButton("##", ImVec2(width, height));
    ImGui::PopID();
    return (ImGui::IsItemHovered() ? 1 : 0) | (clicked ? 2 : 0);
}

// Pole tekstowe; text ma miejsce na capacity bajtów razem z zerem na końcu.
// Kolory: tło, tło pod wskaźnikiem, tło wybranego, litery i zaznaczenie.
EXPORT void gui_field(
    int id, float x, float y, float width, float height, float size,
    float margin, float round, const ImU32* colors,
    char* text, int capacity) {
    ImGui::SetCursorScreenPos(ImVec2(x, y));
    ImGui::PushID(id);
    ImGui::PushFont(nullptr, size);
    ImGui::PushStyleVar(
        ImGuiStyleVar_FramePadding, ImVec2(margin, (height - size) / 2));
    ImGui::PushStyleVar(ImGuiStyleVar_FrameRounding, round);
    ImGui::PushStyleColor(ImGuiCol_FrameBg, colors[0]);
    ImGui::PushStyleColor(ImGuiCol_FrameBgHovered, colors[1]);
    ImGui::PushStyleColor(ImGuiCol_FrameBgActive, colors[2]);
    ImGui::PushStyleColor(ImGuiCol_Text, colors[3]);
    ImGui::PushStyleColor(ImGuiCol_TextSelectedBg, colors[4]);
    ImGui::PushStyleColor(ImGuiCol_InputTextCursor, colors[3]);
    ImGui::SetNextItemWidth(width);
    ImGui::InputText("##", text, capacity);
    ImGui::PopStyleColor(6);
    ImGui::PopStyleVar(2);
    ImGui::PopFont();
    ImGui::PopID();
}

// Zaczyna przewijany obszar o treści wysokiej na content; zwraca, o ile
// treść jest teraz przesunięta w górę. Gdy focus >= 0, najpierw przewija tak,
// żeby było widać to miejsce treści.
EXPORT float gui_scroll_begin(
    int id, float x, float y, float width, float height, float content,
    float focus, ImU32 bar) {
    ImGui::SetCursorScreenPos(ImVec2(x, y));
    ImGui::PushStyleVar(ImGuiStyleVar_ScrollbarSize, 5.0f);
    ImGui::PushStyleColor(ImGuiCol_ScrollbarBg, 0);
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrab, bar);
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrabHovered, bar);
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrabActive, bar);
    ImGui::PushStyleColor(ImGuiCol_ChildBg, 0);
    ImGui::SetNextWindowContentSize(ImVec2(0, content));
    ImGui::BeginChild(id, ImVec2(width, height));
    if (focus >= 0)
        ImGui::SetScrollFromPosY(focus - ImGui::GetScrollY(), 0.5f);
    return ImGui::GetScrollY();
}

EXPORT void gui_scroll_end() {
    ImGui::EndChild();
    ImGui::PopStyleColor(5);
    ImGui::PopStyleVar();
}
