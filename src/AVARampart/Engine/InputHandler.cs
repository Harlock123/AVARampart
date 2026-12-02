namespace AVARampart.Engine;

/// <summary>
/// The gamepad, read through SDL2 (the keyboard and mouse are handled event by event in the view). It reports each
/// button as it is now; the view turns presses into moves.
/// </summary>
public sealed class InputHandler : IDisposable
{
    private readonly ControllerManager _controller = new();

    public void Update() => _controller.Update();

    public bool IsControllerConnected => _controller.IsConnected;

    public bool PadUp => _controller.DPadUp || _controller.LeftStickY < -0.5f;
    public bool PadDown => _controller.DPadDown || _controller.LeftStickY > 0.5f;
    public bool PadLeft => _controller.DPadLeft || _controller.LeftStickX < -0.5f;
    public bool PadRight => _controller.DPadRight || _controller.LeftStickX > 0.5f;
    /// <summary>The stick (or the D-pad as full tilt), for steering the crosshair: each from −1 to 1.</summary>
    public float AimX => _controller.DPadLeft ? -1 : _controller.DPadRight ? 1 : Dead(_controller.LeftStickX);
    public float AimY => _controller.DPadUp ? -1 : _controller.DPadDown ? 1 : Dead(_controller.LeftStickY);
    /// <summary>A: choose, set a cannon, fire, place the wall.</summary>
    public bool PadA => _controller.ButtonA || _controller.RightTrigger > 0.5f;
    /// <summary>B or X: turn the wall piece.</summary>
    public bool PadTurn => _controller.ButtonB || _controller.ButtonX || _controller.RightBumper;
    public bool PadStart => _controller.ButtonStart;
    public bool PadBack => _controller.ButtonBack;

    private static float Dead(float v) => Math.Abs(v) < 0.2f ? 0 : v;

    public void Dispose() => _controller.Dispose();
}
