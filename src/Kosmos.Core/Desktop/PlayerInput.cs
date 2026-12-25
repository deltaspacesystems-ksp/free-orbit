namespace Kosmos.Desktop;

/// <summary>Klawisze, których używa gra, niezależnie od systemu.</summary>
public enum Key
{
#pragma warning disable CS1591 // nazwy mówią wszystko
    W, S, A, D, Q, E,
    Shift, Control,
    Z, X, R, N, P,
    Digit1, Digit2, Digit3,
    Comma, Period,
    F5, F9,
    M, Tab, Escape, Enter,
#pragma warning restore CS1591
}

/// <summary>
/// Zbiera klawisze i ruchy myszy między klatkami i zamienia je na sterowanie.
/// Tu jest cały układ klawiszy na komputerze.
/// </summary>
public sealed class PlayerInput
{
    readonly HashSet<Key> held = [];
    readonly Queue<Command> commands = new();
    float dragX, dragY, zoom;
    int pointerX, pointerY;
    bool pointerPressed, pointerReleased;
    string typed = "";

    /// <summary>
    /// Klawisz wciśnięty. Autopowtarzanie systemu jest pomijane.
    /// </summary>
    public void Press(Key key)
    {
        if (held.Add(key) && CommandFor(key) is { } command)
            commands.Enqueue(command);
    }

    /// <summary>Klawisz puszczony.</summary>
    public void Release(Key key) => held.Remove(key);

    /// <summary>
    /// Wpisano znak, już według układu klawiatury gracza; '\b' to Backspace.
    /// </summary>
    public void Type(char character) => typed += character;

    /// <summary>
    /// Puszcza wszystko, bo okno bez fokusu nie dowie się o puszczeniu.
    /// </summary>
    public void ReleaseAll() => held.Clear();

    /// <summary>
    /// Mysz jest teraz w tym miejscu okna. Z wciśniętym przyciskiem
    /// przeciąga kamerę.
    /// </summary>
    public void MovePointer(int x, int y, bool dragging)
    {
        if (dragging)
        {
            dragX += x - pointerX;
            dragY += y - pointerY;
        }
        (pointerX, pointerY) = (x, y);
    }

    /// <summary>Wciśnięto lewy przycisk.</summary>
    public void PressPointer() => pointerPressed = true;

    /// <summary>Puszczono lewy przycisk.</summary>
    public void ReleasePointer() => pointerReleased = true;

    /// <summary>Obrót kółka w ząbkach, dodatni przybliża.</summary>
    public void Scroll(float notches) => zoom += notches;

    /// <summary>Wyjmuje następne polecenie, jeśli jest.</summary>
    public bool TryTakeCommand(out Command command) =>
        commands.TryDequeue(out command);

    /// <summary>
    /// Sterowanie na tę klatkę. Zeruje ruchy myszy, więc wołać raz na klatkę.
    /// </summary>
    public Controls TakeControls()
    {
        var controls = new Controls
        {
            Steer = new(
                Axis(Key.S, Key.W), Axis(Key.Q, Key.E), Axis(Key.A, Key.D)),
            Throttle = Axis(Key.Shift, Key.Control),
            DragX    = dragX,
            DragY    = dragY,
            Zoom     = zoom,
            Typed    = typed,
            Pointer  =
                new(pointerX, pointerY, pointerPressed, pointerReleased),
        };
        dragX = dragY = zoom = 0;
        typed = "";
        pointerPressed = pointerReleased = false;
        return controls;
    }

    float Axis(Key plus, Key minus) =>
        (held.Contains(plus) ? 1 : 0) - (held.Contains(minus) ? 1 : 0);

    static Command? CommandFor(Key key) => key switch
    {
        Key.Z      => Command.FullThrottle,
        Key.X      => Command.CutThrottle,
        Key.R      => Command.Restart,
        Key.N      => Command.NextRocket,
        Key.P      => Command.NextBody,
        Key.Digit1 => Command.Prograde,
        Key.Digit2 => Command.Retrograde,
        Key.Digit3 => Command.Vertical,
        Key.Period => Command.WarpUp,
        Key.Comma  => Command.WarpDown,
        Key.F5     => Command.QuickSave,
        Key.F9     => Command.QuickLoad,
        Key.M      => Command.Map,
        Key.Tab    => Command.NextFocus,
        Key.Escape => Command.Pause,
        Key.Enter  => Command.Confirm,
        _          => null,
    };
}
