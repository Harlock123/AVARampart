using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AVARampart.Engine;
using AVARampart.Models;

namespace AVARampart.Views;

/// <summary>
/// The screen: a fixed 1024×768 picture scaled to fit the window, with the coast in the middle, the score and the
/// clock along the top, and the phase's help (and the next wall piece) along the bottom. Runs the engine from a
/// 60 Hz timer and turns the mouse, keys and gamepad into moves.
/// </summary>
public sealed partial class GameCanvas : Control
{
    public const double ScreenWidth = 1024;
    public const double ScreenHeight = 768;
    public const double FieldX = 32;
    public const double FieldY = 64;
    public const double Tile = Field.TilePixels;
    public static readonly Rect FieldRect = new(FieldX, FieldY, Field.Columns * Tile, Field.Rows * Tile);
    /// <summary>How fast the keys and the gamepad move the crosshair, in tiles a second.</summary>
    public const double AimSpeed = 22;

    private readonly DispatcherTimer? _timer;
    private DateTime _last = DateTime.Now;
    private double _clock;
    private readonly HashSet<Key> _held = [];
    private readonly Dictionary<string, bool> _padPrev = [];
    private double _padRepeat;

    public GameEngine Engine { get; }
    public SoundManager Sound { get; }
    public InputHandler Input { get; } = new();

    public GameCanvas(bool silent = false) : this(new GameEngine(Environment.TickCount), new SoundManager(silent), startTimer: true) { }

    /// <summary>For tests: an engine of your own, and no timer (call <see cref="Tick"/>).</summary>
    public GameCanvas(GameEngine engine, SoundManager sound, bool startTimer)
    {
        Engine = engine;
        Sound = sound;
        Engine.Sound += Sound.Play;
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        if (startTimer)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) => Tick();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer?.Start();
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        Sound.Dispose();
        Input.Dispose();
    }

    /// <summary>One frame: read the gamepad and the held keys, run the game, redraw.</summary>
    public void Tick()
    {
        var now = DateTime.Now;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _clock += dt;
        Input.Update();
        HandlePad(dt);
        SteerWithKeys(dt);
        Engine.Update(dt);
        InvalidateVisual();
    }

    /// <summary>Lets the screenshot tests set the clock that blinks and animates things.</summary>
    public void SetClock(double seconds) => _clock = seconds;

    private void MoveAim(double dx, double dy)
    {
        var a = Engine.Aim + new Vec(dx, dy);
        Engine.Aim = new Vec(Math.Clamp(a.X, 0, Field.Columns - 0.01), Math.Clamp(a.Y, 0, Field.Rows - 0.01));
        Engine.Cursor = Cell.At(Engine.Aim);
    }

    private void MoveCursor(int dx, int dy)
    {
        var c = Engine.Cursor;
        Engine.Cursor = new Cell(Math.Clamp(c.X + dx, 0, Field.Columns - 1), Math.Clamp(c.Y + dy, 0, Field.Rows - 1));
        Engine.Aim = Engine.Cursor.Center;
    }

    /// <summary>In battle the arrow keys steer the crosshair smoothly while they are held.</summary>
    private void SteerWithKeys(double dt)
    {
        if (Engine.State != GameState.Playing || Engine.Phase != Phase.Battle) return;
        double dx = (_held.Contains(Key.Right) ? 1 : 0) - (_held.Contains(Key.Left) ? 1 : 0);
        double dy = (_held.Contains(Key.Down) ? 1 : 0) - (_held.Contains(Key.Up) ? 1 : 0);
        if (dx != 0 || dy != 0) MoveAim(dx * AimSpeed * dt, dy * AimSpeed * dt);
    }

    // ----- the gamepad -------------------------------------------------------------------------

    private bool Edge(string name, bool now)
    {
        _padPrev.TryGetValue(name, out bool prev);
        _padPrev[name] = now;
        return now && !prev;
    }

    private void HandlePad(double dt)
    {
        var g = Engine;
        var i = Input;
        bool up = Edge("up", i.PadUp), down = Edge("down", i.PadDown), left = Edge("left", i.PadLeft), right = Edge("right", i.PadRight);
        // Held directions repeat, so the cursor can cross the coast quickly.
        if (i.PadUp || i.PadDown || i.PadLeft || i.PadRight)
        {
            _padRepeat += dt;
            if (_padRepeat > 0.3)
            {
                _padRepeat -= 0.06;
                up |= i.PadUp; down |= i.PadDown; left |= i.PadLeft; right |= i.PadRight;
            }
        }
        else _padRepeat = 0;
        bool a = Edge("a", i.PadA), turn = Edge("turn", i.PadTurn);
        bool start = Edge("start", i.PadStart), back = Edge("back", i.PadBack);

        switch (g.State)
        {
            case GameState.Title:
                if (left) g.ChooseCoast(-1);
                if (right) g.ChooseCoast(1);
                if (a || start) g.PressStart();
                break;
            case GameState.Attract or GameState.HighScores:
                if (a || start) g.PressStart();
                break;
            case GameState.Paused:
                if (start) g.Resume();
                if (back) (TopLevel.GetTopLevel(this) as Window)?.Close();
                break;
            case GameState.EnterInitials when g.Initials is { } entry:
                if (up) entry.Cycle(1);
                if (down) entry.Cycle(-1);
                if (left) entry.Back();
                if (right) entry.Move(1);
                if (a || turn) entry.Advance();
                if (start) entry.Finish();
                break;
            case GameState.Playing:
                if (start) { g.Pause(); break; }
                if (g.Phase == Phase.Battle)
                {
                    if (i.AimX != 0 || i.AimY != 0) MoveAim(i.AimX * AimSpeed * dt, i.AimY * AimSpeed * dt);
                    // Holding A keeps firing as cannons come ready.
                    if (i.PadA) g.Fire(g.Aim);
                    break;
                }
                int dx = (right ? 1 : 0) - (left ? 1 : 0), dy = (down ? 1 : 0) - (up ? 1 : 0);
                if (dx != 0 || dy != 0) MoveCursor(dx, dy);
                if (turn) g.Rotate();
                if (a) g.Act();
                break;
        }
    }

    // ----- the keyboard --------------------------------------------------------------------------

    protected override void OnKeyUp(KeyEventArgs e) => _held.Remove(e.Key);

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _held.Clear();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        _held.Add(e.Key);
        var g = Engine;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.S && ctrl)
        {
            SaveScreenshot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"AVARampart_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png"));
            return;
        }
        if (g.State == GameState.EnterInitials && g.Initials is { } entry)
        {
            InitialsKey(entry, e.Key);
            return;
        }
        if (e.Key == Key.M)
        {
            Sound.IsMuted = !Sound.IsMuted;
            return;
        }
        switch (g.State)
        {
            case GameState.Title:
                switch (e.Key)
                {
                    case Key.Left or Key.A: g.ChooseCoast(-1); break;
                    case Key.Right or Key.D: g.ChooseCoast(1); break;
                    case Key.Enter or Key.Space: g.PressStart(); break;
                    case Key.Escape: (TopLevel.GetTopLevel(this) as Window)?.Close(); break;
                }
                return;
            case GameState.Attract or GameState.HighScores:
                if (e.Key is Key.Enter or Key.Space) g.PressStart();
                else if (e.Key == Key.Escape) g.ReturnToTitle();
                return;
            case GameState.Paused:
                if (e.Key == Key.Escape) (TopLevel.GetTopLevel(this) as Window)?.Close();
                else g.Resume();
                return;
            case GameState.GameOver:
                return;
        }

        // Playing. In battle the arrows are steered each frame (SteerWithKeys); elsewhere they step the cursor.
        bool battle = g.Phase == Phase.Battle;
        switch (e.Key)
        {
            case Key.Left when !battle: MoveCursor(-1, 0); break;
            case Key.Right when !battle: MoveCursor(1, 0); break;
            case Key.Up when !battle: MoveCursor(0, -1); break;
            case Key.Down when !battle: MoveCursor(0, 1); break;
            case Key.Enter or Key.Space or Key.Z: g.Act(); break;
            case Key.R or Key.X or Key.LeftShift or Key.RightShift: g.Rotate(); break;
            case Key.P or Key.Escape: g.Pause(); break;
        }
    }

    private static void InitialsKey(InitialsEntry entry, Key key)
    {
        switch (key)
        {
            case Key.Up: entry.Cycle(1); break;
            case Key.Down: entry.Cycle(-1); break;
            case Key.Left or Key.Back: entry.Back(); break;
            case Key.Right: entry.Move(1); break;
            case Key.Space: entry.Advance(); break;
            case Key.Enter: entry.Finish(); break;
            case Key.OemPeriod or Key.Decimal: entry.Type('.'); break;
            case >= Key.A and <= Key.Z: entry.Type((char)('A' + (key - Key.A))); break;
            case >= Key.D0 and <= Key.D9: entry.Type((char)('0' + (key - Key.D0))); break;
            case >= Key.NumPad0 and <= Key.NumPad9: entry.Type((char)('0' + (key - Key.NumPad0))); break;
        }
    }

    // ----- the mouse -----------------------------------------------------------------------------

    /// <summary>A window point to a point on the fixed 1024×768 screen.</summary>
    private Point ToScreen(Point p)
    {
        var (s, ox, oy) = Fit();
        return s <= 0 ? default : new Point((p.X - ox) / s, (p.Y - oy) / s);
    }

    /// <summary>A screen point to a point on the coast, in tiles.</summary>
    public static Vec ToField(Point p) => new((p.X - FieldX) / Tile, (p.Y - FieldY) / Tile);

    /// <summary>A point on the coast to a point on the screen.</summary>
    public static Point ToScreen(Vec v) => new(FieldX + v.X * Tile, FieldY + v.Y * Tile);

    protected override void OnPointerMoved(PointerEventArgs e) => Point(ToScreen(e.GetPosition(this)));

    /// <summary>The mouse over the coast moves the cursor and the crosshair.</summary>
    public void Point(Point p)
    {
        if (!FieldRect.Contains(p) || Engine.State != GameState.Playing) return;
        var v = ToField(p);
        Engine.Aim = v;
        Engine.Cursor = Cell.At(v);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        var p = ToScreen(e.GetPosition(this));
        var g = Engine;
        bool right = e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
        switch (g.State)
        {
            case GameState.Title:
                if (CoastLeftRect.Contains(p)) g.ChooseCoast(-1);
                else if (CoastRightRect.Contains(p)) g.ChooseCoast(1);
                else g.PressStart();
                return;
            case GameState.Attract or GameState.HighScores:
                g.PressStart();
                return;
            case GameState.Paused:
                g.Resume();
                return;
            case not GameState.Playing:
                return;
        }
        if (right) g.Rotate();
        else Click(p);
    }

    /// <summary>A left click while playing: on the coast, it is the phase's move there.</summary>
    public void Click(Point p)
    {
        if (!FieldRect.Contains(p)) return;
        Point(p);
        Engine.Act();
    }

    // ----- screenshots and fitting ---------------------------------------------------------------

    /// <summary>Saves what's on screen as a PNG.</summary>
    public void SaveScreenshot(string path)
    {
        var size = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size);
        bitmap.Render(this);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    /// <summary>How the fixed screen fits the window: scale and letterbox offsets.</summary>
    private (double Scale, double X, double Y) Fit()
    {
        double s = Math.Min(Bounds.Width / ScreenWidth, Bounds.Height / ScreenHeight);
        return (s, (Bounds.Width - ScreenWidth * s) / 2, (Bounds.Height - ScreenHeight * s) / 2);
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        var (s, ox, oy) = Fit();
        if (s <= 0) return;
        using (dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy)))
        using (dc.PushClip(new Rect(0, 0, ScreenWidth, ScreenHeight)))
            DrawScreen(dc);
    }
}
