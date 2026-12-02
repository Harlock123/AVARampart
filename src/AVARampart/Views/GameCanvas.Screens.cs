using Avalonia;
using Avalonia.Media;
using AVARampart.Engine;
using AVARampart.Models;

namespace AVARampart.Views;

public sealed partial class GameCanvas
{
    // ----- where the title's buttons are (the mouse and the drawing share these) -------------------

    public static readonly Rect CoastLeftRect = new(ScreenWidth / 2 - 330, 486, 80, 60);
    public static readonly Rect CoastRightRect = new(ScreenWidth / 2 + 250, 486, 80, 60);
    private const double FooterY = FieldY + Field.Rows * Tile + 4;

    private static string PhaseName(Phase p) => p switch
    {
        Phase.ChooseKeep => "CHOOSE HOME",
        Phase.Cannons => "SET CANNONS",
        Phase.Battle => "BATTLE",
        Phase.Repair => "REPAIR",
        _ => "COUNT",
    };

    // ----- the bar along the top ---------------------------------------------------------------

    private void DrawHud(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Panel, new Rect(0, 0, ScreenWidth, FieldY - 4));
        Text(dc, "SCORE", new Point(FieldX, 16), 22, Dim);
        Text(dc, g.Score.ToString(), new Point(FieldX, 40), 36, White);
        Text(dc, "HIGH", new Point(210, 16), 22, Dim);
        Text(dc, Math.Max(g.HighScores.TopScore, g.Score).ToString(), new Point(210, 40), 36, Cyan);
        Text(dc, "ROUND", new Point(380, 16), 22, Dim);
        Text(dc, g.Round.ToString(), new Point(380, 40), 36, White);
        Text(dc, "FLAGS", new Point(470, 16), 22, Dim);
        for (int i = 0; i < GameEngine.StartingFlags; i++)
        {
            var pole = new Point(474 + i * 22, 28);
            bool have = i < g.Flags;
            dc.DrawLine(Pen(have ? 0xFFD8CFA8 : 0xFF3A4050, 2), pole, pole + new Point(0, 24));
            dc.DrawGeometry(Brush(have ? 0xFFFFD84A : 0xFF2A3040), null, Poly(pole, pole + new Point(14, 4), pole + new Point(0, 9)));
        }

        // The phase and its clock.
        double x0 = 600, x1 = FieldX + Field.Columns * Tile;
        Text(dc, PhaseName(g.Phase), new Point(x0, 18), 30, g.Phase == Phase.Battle ? Red : Gold);
        if (g.Phase != Phase.Tally)
        {
            int secs = (int)Math.Ceiling(g.PhaseLeft);
            bool low = g.PhaseLeft < 5 && _clock % 0.5 < 0.25;
            Text(dc, secs.ToString(), new Point(x1, 20), 32, low ? Red : White, right: true);
            var bar = new Rect(x0, 40, x1 - x0, 10);
            dc.FillRectangle(Brush(0xFF0A0D14), bar);
            double t = Math.Clamp(g.PhaseLeft / g.PhaseLength, 0, 1);
            dc.FillRectangle(Brush(g.PhaseLeft < 5 ? 0xFFFF4A4A : g.Phase == Phase.Battle ? 0xFFFF8A4A : 0xFFFFD84A), new Rect(bar.X, bar.Y, bar.Width * t, bar.Height));
            dc.DrawRectangle(null, Pen(0xFF3A4458, 1), bar);
        }
    }

    // ----- the bar along the bottom ----------------------------------------------------------------

    private void DrawFooter(DrawingContext dc)
    {
        var g = Engine;
        var bar = new Rect(0, FooterY, ScreenWidth, ScreenHeight - FooterY);
        dc.FillRectangle(Panel, bar);
        double y = bar.Center.Y;
        switch (g.Phase)
        {
            case Phase.ChooseKeep:
                Text(dc, "CLICK A KEEP (OR ARROWS AND ENTER) TO MAKE IT HOME: A RING OF WALLS GOES UP ROUND IT", new Point(FieldX, y), 24, White);
                break;
            case Phase.Cannons:
                Text(dc, "SET CANNONS INSIDE YOUR WALLS: CLICK, OR ARROWS AND ENTER", new Point(FieldX, y), 24, White);
                for (int i = 0; i < g.CannonsToPlace; i++)
                {
                    var c = new Point(x: FieldX + Field.Columns * Tile - 14 - i * 30, y);
                    dc.FillRectangle(Brush(0xFF6A4426), new Rect(c.X - 11, c.Y - 11, 22, 22));
                    dc.DrawEllipse(Brush(0xFF2A1C12), null, c, 6, 6);
                    dc.DrawLine(Pen(0xFF101014, 5), c, c + new Point(0, -12));
                }
                break;
            case Phase.Battle:
                Text(dc, "AIM WITH THE MOUSE (OR ARROWS) AND CLICK (OR SPACE) TO FIRE", new Point(FieldX, y), 24, White);
                int afloat = g.Ships.Count(s => !s.Sunk);
                int ready = g.Cannons.Count(c => c.Ready), active = g.Cannons.Count(c => c.Active);
                Text(dc, $"SHIPS {afloat}   RAIDERS {g.Raiders.Count}   GUNS {ready}/{active}", new Point(FieldX + Field.Columns * Tile, y), 26, Gold, right: true);
                break;
            case Phase.Repair:
                Text(dc, "PLACE WALLS TO CLOSE YOUR RING: CLICK OR ENTER.  TURN: RIGHT-CLICK OR R", new Point(FieldX, y), 24, White);
                Text(dc, "NEXT", new Point(850, y), 26, Dim);
                if (g.NextPiece is { } next)
                    foreach (var c in next.Cells)
                    {
                        var r = new Rect(906 + c.X * 15, y - next.Height * 15 / 2.0 + c.Y * 15, 14, 14);
                        dc.FillRectangle(Brush(0xFF5B5964), r);
                        dc.FillRectangle(Brush(Stone), r.Deflate(new Thickness(1, 1, 2, 2)));
                    }
                break;
            case Phase.Tally when g.LastTally is { } t && g.State is not (GameState.GameOver or GameState.EnterInitials):
                // The count: keeps walled in, the land inside, and the cannons they earn.
                bool held = t.Keeps > 0;
                Text(dc, "KEEPS WALLED IN", new Point(FieldX, y), 26, Dim);
                Text(dc, t.Keeps.ToString(), new Point(FieldX + 170, y), 30, held ? Green : Red);
                if (held) Text(dc, $"+{t.KeepPoints}", new Point(FieldX + 200, y), 30, Gold);
                Text(dc, "LAND", new Point(FieldX + 330, y), 26, Dim);
                Text(dc, t.Territory.ToString(), new Point(FieldX + 385, y), 30, White);
                if (held) Text(dc, $"+{t.LandPoints}", new Point(FieldX + 430, y), 30, Gold);
                Text(dc, "CANNONS EARNED", new Point(FieldX + 560, y), 26, Dim);
                Text(dc, held ? t.CannonsEarned.ToString() : "0", new Point(FieldX + 720, y), 30, Cyan);
                if (held && g.Cannons.Count >= GameEngine.MaxCannons)
                    Text(dc, "(GUN PARK FULL)", new Point(FieldX + Field.Columns * Tile, y), 22, Dim, right: true);
                break;
        }
    }

    private void DrawBanner(DrawingContext dc)
    {
        var g = Engine;
        if (g.State == GameState.EnterInitials) return;
        bool sticky = g.State == GameState.GameOver;
        if (string.IsNullOrEmpty(g.Banner) || (!sticky && g.BannerTime > 2.4)) return;
        double fade = sticky ? 1 : Math.Clamp((2.4 - g.BannerTime) / 0.5, 0, 1);
        var mid = new Point(FieldRect.Center.X, BannerY());
        dc.FillRectangle(Brush(Alpha(0xFF000000, 0.55 * fade)), new Rect(FieldX, mid.Y - 40, FieldRect.Width, string.IsNullOrEmpty(g.Banner2) ? 70 : 100));
        uint col = g.State == GameState.GameOver || g.Banner.StartsWith("NO KEEP") ? 0xFFFF4A4A : g.Phase == Phase.Battle ? 0xFFFF8A4A : 0xFFF2F2F2;
        Text(dc, g.Banner, mid, 64, Brush(Alpha(col, fade)), center: true);
        if (!string.IsNullOrEmpty(g.Banner2))
            Text(dc, g.Banner2, new Point(mid.X, mid.Y + 42), 30, Brush(Alpha(0xFFFFD84A, fade)), center: true);
        if (g.State == GameState.GameOver)
            Text(dc, $"SCORE {g.Score}   SHIPS SUNK {g.ShipsSunk}   RAIDERS {g.RaidersSlain}", new Point(mid.X, mid.Y + 80), 26, White, center: true);
    }

    /// <summary>Where the banner goes: in the middle of the larger stretch of coast above or below the home walls.</summary>
    private double BannerY()
    {
        double top = FieldY, bottom = FieldY + Field.Rows * Tile;
        if (Engine.Home is not { } home) return top + 150;
        double ringTop = FieldY + (home.Cell.Y - Coast.Clearance) * Tile, ringBottom = FieldY + (home.Cell.Y + 2 + Coast.Clearance) * Tile;
        bool above = ringTop - top >= bottom - ringBottom;
        double mid = above ? (top + ringTop) / 2 : (ringBottom + bottom) / 2;
        return Math.Clamp(mid - 10, top + 50, bottom - 110);
    }

    private static void Overlay(DrawingContext dc, string big, string small)
    {
        dc.FillRectangle(Brush(0xAA000000), FieldRect);
        Text(dc, big, new Point(FieldRect.Center.X, FieldRect.Center.Y - 20), 72, White, center: true);
        Text(dc, small, new Point(FieldRect.Center.X, FieldRect.Center.Y + 34), 28, Dim, center: true);
    }

    private void DrawAttractCaption(DrawingContext dc)
    {
        var r = new Rect(FieldX, FieldRect.Bottom - 50, FieldRect.Width, 44);
        dc.FillRectangle(Brush(0xAA000000), r);
        if (_clock % 1 < 0.65)
            Text(dc, "DEMONSTRATION  -  PRESS ENTER OR CLICK TO PLAY", r.Center, 30, Gold, center: true);
    }

    // ----- title, tables and initials --------------------------------------------------------------

    private void DrawTitle(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xD8060910), new Rect(0, 0, ScreenWidth, ScreenHeight));
        double cx = ScreenWidth / 2;
        Text(dc, "AVA", new Point(cx, 60), 56, Dim, center: true);
        Text(dc, "RAMPART", new Point(cx, 124), 124, Gold, center: true);
        Text(dc, "WALL IN YOUR KEEP. SINK THE FLEET.", new Point(cx, 194), 32, White, center: true);

        // A round in three steps, each with a picture.
        string[] steps = ["1  SET CANNONS", "2  BATTLE", "3  REPAIR"];
        string[] notes = ["INSIDE YOUR WALLS", "AIM, FIRE, SINK", "CLOSE THE RING IN TIME"];
        for (int i = 0; i < 3; i++)
        {
            double x = cx - 300 + i * 300;
            var at = new Point(x, 268);
            switch (i)
            {
                case 0:
                    dc.FillRectangle(Brush(0xFF6A4426), new Rect(at.X - 14, at.Y - 14, 28, 28));
                    dc.DrawEllipse(Brush(0xFF2A1C12), null, at, 8, 8);
                    var tip = at + new Point(Math.Cos(_clock) * 15, -Math.Abs(Math.Sin(_clock)) * 15 - 2);
                    dc.DrawLine(Pen(0xFF101014, 7), at, tip);
                    break;
                case 1:
                    dc.DrawGeometry(Brush(0xFF7A3F22), Pen(0xFF1A0E08, 1.5), Poly(at + new Point(16, 0), at + new Point(8, 6), at + new Point(-16, 5), at + new Point(-16, -5), at + new Point(8, -6)));
                    dc.DrawGeometry(Brush(0xFFF0EAD8), null, Poly(at + new Point(-2, -12), at + new Point(4, -11), at + new Point(4, 11), at + new Point(-2, 12)));
                    if (_clock % 1.2 < 0.6)
                        dc.DrawEllipse(Brush(0xFFFFB040), null, at + new Point(-30 + (_clock % 1.2) * 40, -20), 3, 3);
                    break;
                default:
                    foreach (var (px, py) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (-1, 1) })
                    {
                        var r = new Rect(at.X - 8 + px * 16, at.Y - 8 + py * 16, 16, 16);
                        dc.FillRectangle(Brush(0xFF5B5964), r);
                        dc.FillRectangle(Brush(Stone), r.Deflate(new Thickness(1, 1, 2, 2)));
                    }
                    break;
            }
            Text(dc, steps[i], new Point(x, 314), 28, White, center: true);
            Text(dc, notes[i], new Point(x, 340), 22, Dim, center: true);
        }
        Text(dc, "CUTTERS, GALLEONS, AND BARGES THAT PUT RAIDERS ASHORE", new Point(cx, 392), 24, Dim, center: true);
        Text(dc, "NO KEEP WALLED IN AT THE COUNT COSTS A FLAG.  LOSE THREE AND THE COAST IS LOST", new Point(cx, 418), 22, Red, center: true);

        // The coast chooser.
        Text(dc, "BATTLEFIELD", new Point(cx, 470), 26, Dim, center: true);
        Text(dc, g.Coast.Name, new Point(cx, 512), 54, Cyan, center: true);
        Text(dc, g.Coast.Blurb, new Point(cx, 552), 24, White, center: true);
        Text(dc, "<", CoastLeftRect.Center, 64, _clock % 1 < 0.5 ? Cyan : Dim, center: true);
        Text(dc, ">", CoastRightRect.Center, 64, _clock % 1 < 0.5 ? Cyan : Dim, center: true);
        Text(dc, $"{g.CoastIndex + 1} OF {Coast.All.Count}   LEFT/RIGHT TO CHOOSE", new Point(cx, 582), 22, Dim, center: true);

        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK TO START", new Point(cx, 640), 40, White, center: true);
        Text(dc, "MOUSE, KEYBOARD OR GAMEPAD   ESC QUITS", new Point(cx, 690), 24, Dim, center: true);
        Text(dc, $"HIGH SCORE {g.HighScores.TopScore}", new Point(cx, 718), 26, Cyan, center: true);
        Text(dc, "© 2026 LONNIE WATSON", new Point(cx, 746), 20, Dim, center: true);
    }

    private void DrawHighScores(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xBB000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        double cx = ScreenWidth / 2;
        Text(dc, "LORDS OF THE COAST", new Point(cx, 100), 60, Gold, center: true);
        Text(dc, "RANK      SCORE   NAME  ROUND", new Point(cx, 170), 30, Dim, center: true);
        var table = Engine.HighScores.Entries;
        for (int i = 0; i < table.Count; i++)
        {
            var e = table[i];
            bool fresh = i == Engine.NewEntryIndex;
            if (fresh && _clock % 0.5 > 0.35) continue;
            var brush = fresh ? Gold : i == 0 ? Cyan : White;
            string place = i switch { 0 => "1ST", 1 => "2ND", 2 => "3RD", _ => $"{i + 1}TH" };
            Text(dc, $"{place,-4}  {e.Score,9}    {e.Initials}    {e.Round,3}", new Point(cx, 210 + i * 40), 38, brush, center: true);
        }
        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK TO PLAY", new Point(cx, 680), 36, White, center: true);
    }

    private void DrawInitials(DrawingContext dc)
    {
        var entry = Engine.Initials;
        if (entry is null) return;
        var box = new Rect(FieldRect.Center.X - 300, FieldY + 300, 600, 220);
        dc.FillRectangle(Brush(0xEE10141E), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), box);
        Text(dc, "A NEW HIGH SCORE!", new Point(box.Center.X, box.Y + 34), 44, Gold, center: true);
        Text(dc, $"SCORE {Engine.Score}   ROUND {Engine.Round}", new Point(box.Center.X, box.Y + 74), 30, White, center: true);
        for (int i = 0; i < HighScoreTable.InitialsLength; i++)
        {
            var at = new Point(box.Center.X - 60 + i * 60, box.Y + 130);
            bool cursor = i == entry.Cursor;
            Text(dc, entry.Initials[i].ToString(), at, 72, cursor ? Gold : White, center: true);
            if (cursor && _clock % 0.6 < 0.4)
                dc.FillRectangle(Gold, new Rect(at.X - 18, at.Y + 32, 36, 4));
        }
        Text(dc, "TYPE, OR UP/DOWN AND SPACE.  ENTER WHEN DONE", new Point(box.Center.X, box.Bottom - 22), 22, Dim, center: true);
    }
}
