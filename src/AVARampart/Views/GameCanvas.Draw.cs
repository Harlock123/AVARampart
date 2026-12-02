using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AVARampart.Engine;
using AVARampart.Models;

namespace AVARampart.Views;

public sealed partial class GameCanvas
{
    private static readonly Dictionary<uint, IBrush> BrushCache = [];
    private static readonly Dictionary<(uint, double), IPen> PenCache = [];
    private static readonly Typeface Retro = new(new FontFamily("avares://AVARampart/Assets/Fonts#VT323"));

    private static IBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
            BrushCache[argb] = b = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
        return b;
    }

    private static IPen Pen(uint argb, double width)
    {
        if (!PenCache.TryGetValue((argb, width), out var p))
            PenCache[(argb, width)] = p = new ImmutablePen((IImmutableBrush)Brush(argb), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        return p;
    }

    private static uint Lighten(uint argb, double k)
    {
        uint Mix(int shift) => (uint)(((argb >> shift) & 0xFF) + (255 - ((argb >> shift) & 0xFF)) * k) << shift;
        return (argb & 0xFF000000) | Mix(16) | Mix(8) | Mix(0);
    }

    private static uint Alpha(uint argb, double a) => ((uint)Math.Clamp(a * 255, 0, 255) << 24) | (argb & 0xFFFFFF);

    private static readonly IBrush White = Brush(0xFFF2F2F2);
    private static readonly IBrush Gold = Brush(0xFFFFD84A);
    private static readonly IBrush Red = Brush(0xFFFF4A4A);
    private static readonly IBrush Green = Brush(0xFF6CF07A);
    private static readonly IBrush Cyan = Brush(0xFF5CE1FF);
    private static readonly IBrush Dim = Brush(0xFF8A93A6);
    private static readonly IBrush Panel = Brush(0xFF141A26);

    private const uint SeaDeep = 0xFF10365A;
    private const uint SeaShallow = 0xFF1B5A80;
    private const uint Grass = 0xFF3D7436;
    private const uint Grass2 = 0xFF437B3B;
    private const uint Sand = 0xFFC9B479;
    private const uint Stone = 0xFF9C9AA4;

    private static Point P(Vec v) => ToScreen(v);
    private static Rect CellRect(Cell c) => new(FieldX + c.X * Tile, FieldY + c.Y * Tile, Tile, Tile);

    private void DrawScreen(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xFF0A0D14), new Rect(0, 0, ScreenWidth, ScreenHeight));
        var g = Engine;
        DrawField(dc);
        switch (g.State)
        {
            case GameState.Title:
                DrawTitle(dc);
                return;
            case GameState.HighScores:
                DrawHighScores(dc);
                return;
        }
        DrawHud(dc);
        DrawFooter(dc);
        DrawBanner(dc);
        if (g.State == GameState.Paused) Overlay(dc, "PAUSED", "ANY KEY TO GO ON   ESC QUITS");
        if (g.State == GameState.Attract) DrawAttractCaption(dc);
        if (g.State == GameState.EnterInitials) DrawInitials(dc);
    }

    // ----- the coast -----------------------------------------------------------------------------

    private void DrawField(DrawingContext dc)
    {
        var g = Engine;
        var coast = g.Coast;
        using var clip = dc.PushClip(FieldRect);
        dc.FillRectangle(Brush(SeaDeep), FieldRect);

        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                var c = new Cell(x, y);
                int shore = coast.Shore[x, y];
                if (!coast.Land[x, y])
                {
                    if (shore <= 2) dc.FillRectangle(Brush(shore == 1 ? SeaShallow : 0xFF154870), CellRect(c));
                    continue;
                }
                uint col = shore == 1 ? Sand : ((x * 7 + y * 13) % 5 == 0 ? Grass2 : Grass);
                if (g.Territory[x, y]) col = (x + y) % 2 == 0 ? 0xFF8C8F45 : 0xFF959848;
                dc.FillRectangle(Brush(col), CellRect(c));
            }

        // Glints on the water, drifting.
        for (int i = 0; i < 70; i++)
        {
            double gx = (i * 37.3 + _clock * (0.6 + i % 3 * 0.2)) % Field.Columns;
            double gy = (i * 23.7) % Field.Rows;
            var cell = Cell.At(new Vec(gx, gy));
            if (!coast.IsSea(cell) || coast.Shore[cell.X, cell.Y] < 2) continue;
            double a = 0.25 + 0.2 * Math.Sin(_clock * 2 + i);
            var p = P(new Vec(gx, gy));
            dc.DrawLine(Pen(Alpha(0xFFBFE6FF, a), 1.5), p, p + new Point(7, 0));
        }

        // Craters.
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                if (g.Craters[x, y])
                {
                    var c = new Cell(x, y).Center;
                    dc.DrawEllipse(Brush(0xFF2B1E14), null, P(c), 7, 6);
                    dc.DrawEllipse(Brush(0xFF14100C), null, P(c), 4, 3.5);
                    if ((x * 5 + y * 3 + (int)(_clock * 6)) % 4 == 0)
                        dc.DrawEllipse(Brush(0xFFFF7A2A), null, P(c) + new Point(1, -1), 1.6, 1.6);
                }

        DrawWalls(dc);
        foreach (var k in g.Keeps) DrawKeep(dc, k);
        foreach (var c in g.Cannons) DrawCannon(dc, c);
        foreach (var r in g.Raiders) DrawRaider(dc, r);
        foreach (var s in g.Ships) DrawShip(dc, s);
        DrawCursor(dc);
        foreach (var b in g.Balls) DrawBall(dc, b);
        foreach (var e in g.Effects) DrawEffect(dc, e);
    }

    private void DrawWalls(DrawingContext dc)
    {
        var g = Engine;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                if (!g.Walls[x, y]) continue;
                var r = CellRect(new Cell(x, y));
                dc.FillRectangle(Brush(0xFF5B5964), r);
                dc.FillRectangle(Brush(Stone), r.Deflate(new Thickness(1, 1, 2, 2)));
                dc.FillRectangle(Brush(0xFFC9C7D0), new Rect(r.X + 1, r.Y + 1, Tile - 3, 2));
                dc.FillRectangle(Brush(0xFFC9C7D0), new Rect(r.X + 1, r.Y + 1, 2, Tile - 3));
                // Mortar: a course line, and joints that alternate row by row.
                dc.FillRectangle(Brush(0xFF74727C), new Rect(r.X + 1, r.Y + 7, Tile - 2, 1));
                double j = y % 2 == 0 ? 8 : 4;
                dc.FillRectangle(Brush(0xFF74727C), new Rect(r.X + j, r.Y + 1, 1, 6));
                dc.FillRectangle(Brush(0xFF74727C), new Rect(r.X + (j + 6) % 14 + 1, r.Y + 8, 1, 6));
            }
    }

    private void DrawKeep(DrawingContext dc, Keep k)
    {
        var r = new Rect(FieldX + k.Cell.X * Tile, FieldY + k.Cell.Y * Tile, Tile * 2, Tile * 2);
        bool lit = k.Enclosed;
        uint body = lit ? 0xFFD8CFA8 : 0xFF8F8C80;
        dc.FillRectangle(Brush(0xFF3A3830), r.Deflate(1));
        dc.FillRectangle(Brush(body), r.Deflate(3));
        // Crenellations round the top.
        for (int i = 0; i < 4; i++)
        {
            dc.FillRectangle(Brush(0xFF3A3830), new Rect(r.X + 4 + i * 7, r.Y + 3, 3, 3));
            dc.FillRectangle(Brush(0xFF3A3830), new Rect(r.X + 4 + i * 7, r.Bottom - 6, 3, 3));
        }
        dc.FillRectangle(Brush(lit ? 0xFFB0A57C : 0xFF6F6C62), r.Deflate(9));
        dc.FillRectangle(Brush(0xFF2A2620), new Rect(r.Center.X - 2.5, r.Center.Y - 1, 5, 7));
        // A flag: gold over home, blue over a keep walled in, none over the rest.
        if (k.Home || lit)
        {
            var pole = new Point(r.Center.X + 6, r.Y - 4);
            dc.DrawLine(Pen(0xFF2A2620, 1.5), pole, pole + new Point(0, 14));
            double wave = Math.Sin(_clock * 6 + k.Cell.X) * 1.5;
            var flag = Poly(pole, pole + new Point(11, 3 + wave), pole + new Point(0, 7));
            dc.DrawGeometry(Brush(k.Home ? 0xFFFFD84A : 0xFF5CB8FF), null, flag);
        }
    }

    private void DrawCannon(DrawingContext dc, Cannon c)
    {
        var center = P(c.Center);
        uint wood = c.Active ? 0xFF6A4426 : 0xFF4A4038;
        dc.FillRectangle(Brush(0xFF2A1C12), new Rect(center.X - 14, center.Y - 14, 28, 28));
        dc.FillRectangle(Brush(wood), new Rect(center.X - 12, center.Y - 12, 24, 24));
        dc.DrawEllipse(Brush(0xFF2A1C12), null, center, 8, 8);
        var dir = Vec.FromAngle(c.Heading);
        double len = 15 - c.Recoil * 4;
        var tip = center + new Point(dir.X * len, dir.Y * len);
        dc.DrawLine(Pen(0xFF101014, 7), center, tip);
        dc.DrawLine(Pen(c.Active ? 0xFF4A4A56 : 0xFF3A3A40, 3), center, tip);
        if (c.Flash > 0)
            dc.DrawEllipse(Brush(Alpha(0xFFFFE07A, c.Flash / 0.15)), null, tip + new Point(dir.X * 3, dir.Y * 3), 5, 5);
        // Health: a pip for each hit it can still take.
        for (int i = 0; i < c.Health; i++)
            dc.FillRectangle(Brush(c.Health == 1 ? 0xFFFF6A4A : 0xFF6CF07A), new Rect(center.X - 10 + i * 7, center.Y + 9, 5, 3));
        if (!c.Active && Engine.Phase == Phase.Battle)
            Text(dc, "OFF", center + new Point(0, -3), 15, Dim, center: true);
        else if (c.Active && Engine.Phase == Phase.Battle && !c.Ready)
        {
            double t = Math.Clamp(1 - c.Reload / Cannon.ReloadSeconds, 0, 1);
            dc.FillRectangle(Brush(0xFF101014), new Rect(center.X - 12, center.Y - 13, 24, 3));
            dc.FillRectangle(Gold, new Rect(center.X - 12, center.Y - 13, 24 * t, 3));
        }
    }

    private void DrawRaider(DrawingContext dc, Raider r)
    {
        var p = P(r.Pos);
        double bob = r.Next is not null ? Math.Abs(Math.Sin(r.Step * 12)) * 2 : 0;
        dc.DrawEllipse(Brush(0x55000000), null, p + new Point(0, 5), 5, 2);
        dc.FillRectangle(Brush(0xFFB02A2A), new Rect(p.X - 3, p.Y - 3 - bob, 6, 7));
        dc.DrawEllipse(Brush(0xFFE8C090), null, p + new Point(0, -6 - bob), 3, 3);
        dc.DrawLine(Pen(0xFF3A2A1A, 1.5), p + new Point(-2, -10 - bob), p + new Point(2, -10 - bob));
        if (r.Hack > 0)
        {
            double swing = Math.Sin(r.Hack * 10) * 4;
            dc.DrawLine(Pen(0xFFCCCCCC, 1.5), p + new Point(3, -2 - bob), p + new Point(7, -6 + swing));
        }
    }

    private void DrawShip(DrawingContext dc, Ship s)
    {
        var p = P(s.Pos);
        double sink = s.Sinking;
        double scale = Tile * (1 - sink * 0.4);
        double a = 1 - sink;
        var spec = s.Spec;
        double len = s.Kind switch { ShipKind.Galleon => 2.7, ShipKind.Barge => 2.0, _ => 1.8 };
        double wid = s.Kind switch { ShipKind.Galleon => 1.1, ShipKind.Barge => 1.0, _ => 0.7 };
        var fwd = Vec.FromAngle(s.Heading + sink * 0.6);
        var side = new Vec(-fwd.Y, fwd.X);
        Point L(double f, double sd) => p + new Point((fwd.X * f + side.X * sd) * scale, (fwd.Y * f + side.Y * sd) * scale);

        // The wake, then the hull.
        if (s.Velocity.Length > 0.1)
        {
            // The wake: a pale vee spreading behind the stern.
            dc.DrawGeometry(Brush(Alpha(0xFFDDEEFF, 0.16 * a)), null,
                Poly(L(-len / 2 + 0.1, wid * 0.35), L(-len / 2 - 0.9, wid * 0.75), L(-len / 2 - 0.9, -wid * 0.75), L(-len / 2 + 0.1, -wid * 0.35)));
        }
        uint hull = s.Hit > 0 && s.Hit % 0.1 < 0.05 ? 0xFFFFFFFF : s.Kind switch
        {
            ShipKind.Galleon => 0xFF5A2E1A,
            ShipKind.Barge => 0xFF6E5638,
            _ => 0xFF7A3F22,
        };
        var shape = s.Kind == ShipKind.Barge
            ? Poly(L(len / 2, wid * 0.35), L(len / 2 - 0.2, wid / 2), L(-len / 2, wid / 2), L(-len / 2, -wid / 2), L(len / 2 - 0.2, -wid / 2), L(len / 2, -wid * 0.35))
            : Poly(L(len / 2, 0), L(len / 4, wid / 2), L(-len / 2, wid * 0.4), L(-len / 2, -wid * 0.4), L(len / 4, -wid / 2));
        dc.DrawGeometry(Brush(Alpha(hull, a)), Pen(Alpha(0xFF1A0E08, a), 1.5), shape);
        dc.DrawGeometry(Brush(Alpha(0xFF9A6A3E, a)), null, s.Kind == ShipKind.Barge
            ? Poly(L(len / 2 - 0.3, wid * 0.3), L(-len / 2 + 0.15, wid * 0.3), L(-len / 2 + 0.15, -wid * 0.3), L(len / 2 - 0.3, -wid * 0.3))
            : Poly(L(len / 4, wid * 0.3), L(-len / 2 + 0.15, wid * 0.25), L(-len / 2 + 0.15, -wid * 0.25), L(len / 4, -wid * 0.3)));

        switch (s.Kind)
        {
            case ShipKind.Cutter:
                Sail(L(0.1, 0), 0.75);
                break;
            case ShipKind.Galleon:
                Sail(L(0.75, 0), 0.8);
                Sail(L(0, 0), 1.05);
                Sail(L(-0.7, 0), 0.8);
                // A red pennant at the stern.
                dc.DrawLine(Pen(Alpha(0xFFE03030, a), 2), L(-len / 2 + 0.1, 0), L(-len / 2 - 0.25, 0.15));
                break;
            case ShipKind.Barge:
                for (int i = 0; i < s.Raiders; i++)
                    dc.DrawEllipse(Brush(Alpha(0xFFB02A2A, a)), null, L(0.45 - i * 0.45, 0), 3, 3);
                if (s.Raiders == 0)
                    dc.FillRectangle(Brush(Alpha(0xFF4A3A26, a)), new Rect(L(0, 0) - new Point(4, 4), new Size(8, 8)));
                break;
        }
        if (s.MaxHealth > 1 && !s.Sunk)
            for (int i = 0; i < s.MaxHealth; i++)
                dc.FillRectangle(Brush(i < s.Health ? 0xFFFFD84A : 0xFF3A3020), new Rect(p.X - s.MaxHealth * 3 + i * 6, p.Y - wid * scale - 8, 4, 3));

        void Sail(Point at, double size)
        {
            var w = side * (size * 0.55 * scale);
            var f = fwd * (0.18 * scale);
            dc.DrawGeometry(Brush(Alpha(0xFFF0EAD8, a)), Pen(Alpha(0xFF8A8270, a), 1),
                Poly(at + new Point(w.X, w.Y), at + new Point(w.X + f.X, w.Y + f.Y) - new Point(w.X * 0.1, w.Y * 0.1),
                     at - new Point(w.X, w.Y) + new Point(f.X, f.Y) + new Point(w.X * 0.1, w.Y * 0.1), at - new Point(w.X, w.Y)));
        }
    }

    private void DrawBall(DrawingContext dc, Ball b)
    {
        var ground = P(b.Pos);
        dc.DrawEllipse(Brush(0x66000000), null, ground, 3.5, 2);
        var up = ground - new Point(0, b.Height * Tile);
        if (b.Enemy)
        {
            dc.DrawEllipse(Brush(0x66FF6A2A), null, up, 6, 6);
            dc.DrawEllipse(Brush(0xFFFFB040), null, up, 3.2, 3.2);
        }
        else
        {
            dc.DrawEllipse(Brush(0xFF101014), null, up, 4, 4);
            dc.DrawEllipse(Brush(0xFF6A6A78), null, up - new Point(1, 1), 1.4, 1.4);
        }
    }

    private void DrawEffect(DrawingContext dc, Engine.Effect e)
    {
        var p = P(e.Pos);
        double t = e.T;
        switch (e.Kind)
        {
            case EffectKind.Blast:
                dc.DrawEllipse(Brush(Alpha(0xFFFFC040, 1 - t)), null, p, (6 + 14 * t) * e.Size, (6 + 14 * t) * e.Size);
                dc.DrawEllipse(Brush(Alpha(0xFFFFF0B0, 1 - t)), null, p, (3 + 6 * t) * e.Size, (3 + 6 * t) * e.Size);
                break;
            case EffectKind.Splash:
                for (int i = 0; i < 2; i++)
                {
                    double r = (4 + 16 * t - i * 5) * e.Size;
                    if (r > 0) dc.DrawEllipse(null, Pen(Alpha(0xFFE8F6FF, (1 - t) * 0.9), 2), p, r, r * 0.6);
                }
                if (t < 0.4) dc.DrawEllipse(Brush(Alpha(0xFFFFFFFF, 0.8 - t * 2)), null, p - new Point(0, 8 * t * e.Size), 3 * e.Size, 5 * e.Size);
                break;
            case EffectKind.Rubble:
                for (int i = 0; i < 6; i++)
                {
                    double ang = i * 1.05 + e.Pos.X;
                    var q = p + new Point(Math.Cos(ang) * 14 * t, Math.Sin(ang) * 14 * t - 10 * t * (1 - t));
                    dc.FillRectangle(Brush(Alpha(Stone, 1 - t)), new Rect(q.X - 2, q.Y - 2, 4, 4));
                }
                dc.DrawEllipse(Brush(Alpha(0xFFB0A898, 0.6 * (1 - t))), null, p, 6 + 10 * t, 6 + 10 * t);
                break;
            case EffectKind.Smoke:
                dc.DrawEllipse(Brush(Alpha(0xFF5A5450, 0.7 * (1 - t))), null, p - new Point(0, 12 * t), 5 + 9 * t, 5 + 9 * t);
                break;
            case EffectKind.Dust:
                dc.DrawEllipse(null, Pen(Alpha(0xFFD8C8A0, 1 - t), 2), p, (4 + 14 * t) * e.Size, (3 + 10 * t) * e.Size);
                break;
            case EffectKind.Popup:
                Text(dc, e.Text, p - new Point(0, 18 * t + 8), 22, Brush(Alpha(e.Color, 1 - t * t)), center: true);
                break;
            case EffectKind.Enclose:
                double half = (16 + 40 * t) * e.Size;
                dc.DrawRectangle(null, Pen(Alpha(0xFFFFD84A, 1 - t), 3), new Rect(p.X - half, p.Y - half, half * 2, half * 2));
                break;
        }
    }

    // ----- the cursor in each phase ---------------------------------------------------------------

    private void DrawCursor(DrawingContext dc)
    {
        var g = Engine;
        if (!g.InGame) return;
        bool blink = _clock % 0.5 < 0.3;
        switch (g.Phase)
        {
            case Phase.ChooseKeep:
                var chosen = g.KeepAt(g.Cursor) ?? g.Keeps.OrderBy(k => Vec.Distance(k.Center, g.Cursor.Center)).First();
                foreach (var k in g.Keeps)
                {
                    var r = new Rect(FieldX + k.Cell.X * Tile, FieldY + k.Cell.Y * Tile, Tile * 2, Tile * 2).Inflate(3);
                    dc.DrawRectangle(null, Pen(k == chosen ? 0xFFFFD84A : Alpha(0xFFFFFFFF, blink ? 0.5 : 0.25), k == chosen ? 3 : 1.5), r);
                }
                // The ring that will go up round it, dotted.
                foreach (var c in Coast.Ring(chosen.Cell))
                    dc.DrawRectangle(null, Pen(Alpha(0xFFFFD84A, blink ? 0.9 : 0.5), 1), CellRect(c).Deflate(3));
                break;
            case Phase.Cannons when g.CannonsToPlace > 0:
                bool ok = g.CanPlaceCannon(g.Cursor);
                var cr = new Rect(FieldX + g.Cursor.X * Tile, FieldY + g.Cursor.Y * Tile, Tile * 2, Tile * 2);
                dc.FillRectangle(Brush(ok ? 0x6640FF60u : 0x66FF4040u), cr);
                dc.DrawRectangle(null, Pen(ok ? 0xFF6CF07A : 0xFFFF4A4A, 2), cr);
                dc.DrawEllipse(null, Pen(ok ? 0xFF6CF07A : 0xFFFF4A4A, 2), cr.Center, 8, 8);
                break;
            case Phase.Repair when g.Piece is { } piece:
                bool fits = g.CanPlacePiece(g.Cursor);
                foreach (var c in piece.At(g.Cursor))
                {
                    if (!Field.Inside(c)) continue;
                    var r = CellRect(c);
                    bool cellOk = g.Free(c);
                    dc.FillRectangle(Brush(fits ? (blink ? 0xCCB8B6C0 : 0xAA9C9AA4) : cellOk ? 0x88B8B6C0 : 0xAAFF4040), r);
                    dc.DrawRectangle(null, Pen(fits ? 0xFFFFFFFF : 0xFFFF6A6A, 1), r.Deflate(0.5));
                }
                break;
            case Phase.Battle:
                var a = P(g.Aim);
                uint col = g.Cannons.Any(c => c.Ready) ? 0xFFFFD84A : 0xFF8A93A6;
                dc.DrawEllipse(null, Pen(0x88000000, 4), a, 10, 10);
                dc.DrawEllipse(null, Pen(col, 2), a, 10, 10);
                dc.DrawLine(Pen(col, 2), a - new Point(16, 0), a - new Point(5, 0));
                dc.DrawLine(Pen(col, 2), a + new Point(5, 0), a + new Point(16, 0));
                dc.DrawLine(Pen(col, 2), a - new Point(0, 16), a - new Point(0, 5));
                dc.DrawLine(Pen(col, 2), a + new Point(0, 5), a + new Point(0, 16));
                break;
        }
    }

    // ----- helpers -------------------------------------------------------------------------------

    private static StreamGeometry Poly(params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], true);
            for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i]);
            ctx.EndFigure(true);
        }
        return geo;
    }

    private static void Text(DrawingContext dc, string text, Point at, double size, IBrush brush, bool center = false, bool right = false)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, brush);
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
