using System.Numerics;
using Sahar.Core.Geometry;
using Sahar.Core.Motion;
using Sahar.Engine.Render;
using Sahar.Engine.Senses;
using Windows.UI.Composition;

namespace Sahar.Engine.Motion;

/// <summary>
/// 0.22 her heart's moves (motions 38–47; the owner's sheets M3 #70–74, M4 #76–81, values in Core
/// <see cref="HeartMoves"/>) and 0.25 the sheet moves (48–72, Core <see cref="SheetMoves"/>): the sheet's keys played on
/// her character (rotation about her middle, scale from her bottom, offset in body widths, opacity) or a small circle on
/// the motion clock; 0.25 adds her window travelling the sheet's keys or path (mirrored so it fits, never ending on the
/// pointer), going toward a target the trigger gives (a window that closed, the bar), a glide to an anchor first (the
/// bar, the clock, the Start corner) and the props the sheet draws (Render.MoveProps). Her face for it, then a little
/// spring settle (her squish) and back to hovering. Sheet #73 is Shy (17) and #75 Yawn (30), already hers.
/// </summary>
internal sealed partial class MotionController
{
    private bool _heartMove;
    private MoveProps? _props;
    private Vector2? _nextTarget;
    private float? _nextSide;

    /// <summary>0.25: the next sheet move's target (her top-left, px) and side (−1: what she turns to is on her left).
    /// Set by a trigger just before <see cref="Play"/>; the show and the link leave them empty (a default is chosen).</summary>
    public void Aim(Vector2? target, float? side)
    {
        _nextTarget = target;
        _nextSide = side;
    }

    private bool PlayHeart(MotionKind k)
    {
        if ((HeartMoves.Of(k) ?? SheetMoves.Of(k)) is not { } m) return false;
        var target = _nextTarget;
        var side = _nextSide;
        _nextTarget = null;
        _nextSide = null;
        Reset(k);
        if (m.Anchor == MoveAnchor.StartCorner && StartPeekStart(m)) return true;
        if (m.Anchor is MoveAnchor.Taskbar or MoveAnchor.Clock)
        {
            // A glide to where the sheet starts (the bar's top, beside the clock), then the keys.
            _step = Travel(AnchorSpot(m.Anchor), 0.8f, Smooth, done: () => { if (Current == k) StartHeartMove(m, target, side); });
            UpdateTicker();
            return true;
        }
        StartHeartMove(m, target, side);
        return true;
    }

    /// <summary>Her top-left on the bar's top edge (under her, or at its right end beside the clock).</summary>
    private Vector2 AnchorSpot(MoveAnchor a)
    {
        var work = Monitor.WorkF;
        float dip = Monitor.DpiScale;
        float x = a == MoveAnchor.Clock ? work.Right - BodySize.X - 10 * dip : Math.Clamp(TopLeft.X, work.X, work.Right - BodySize.X);
        return new Vector2(x, work.Bottom - BodySize.Y);
    }

    private void StartHeartMove(HeartMove m, Vector2? target = null, float? side = null)
    {
        var c = _v.Root.Compositor;
        float bw = BodySize.X;
        var cycle = TimeSpan.FromSeconds(m.Cycle);
        _heartMove = true;
        // The sheet draws what she turns to on her left; on her right everything mirrors (#47 the pointer, #57 the window).
        float flip = m.LeanToPointer ? -(side ?? PointerSide()) : 1f;
        if (m.Expression is { } key) _express(key, false);
        else if (m.Eyes is { } eyes && m.Mouth is { } mouth) _face(eyes, mouth, m.Seconds);
        T Times<T>(T a) where T : KeyFrameAnimation
        {
            a.Duration = cycle;
            a.IterationBehavior = AnimationIterationBehavior.Count;
            a.IterationCount = m.Cycles;
            return a;
        }
        if (m.Rotate is { } rot)
        {
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var k in rot) a.InsertKeyFrame(k.T, k.V * flip);
            _v.Character.CenterPoint = new Vector3(BodyOffset + BodySize / 2, 0);   // about her middle, as the sheet
            _v.Character.StartAnimation("RotationAngleInDegrees", Times(a));
        }
        if (m.Scale is { } sc)
        {
            var a = c.CreateVector3KeyFrameAnimation();
            foreach (var k in sc) a.InsertKeyFrame(k.T, new Vector3(k.V.X, k.V.Y, 1));
            _v.Character.CenterPoint = new Vector3(BodyOffset.X + BodySize.X / 2, BodyOffset.Y + BodySize.Y, 0);   // from her bottom
            _v.Character.StartAnimation("Scale", Times(a));
            BodyScaleBusy = true;
        }
        if (m.Offset is { } off)
        {
            var a = c.CreateVector3KeyFrameAnimation();
            foreach (var k in off) a.InsertKeyFrame(k.T, new Vector3(k.V.X * bw * flip, k.V.Y * bw, 0));
            _v.Character.StartAnimation("Offset", Times(a));
        }
        if (m.Opacity is { } op)
        {
            // A travelling move's opacity spans the whole move once (#89 fades as she sinks, #92 vanishes and comes back).
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var k in op) a.InsertKeyFrame(k.T, k.V);
            _v.Character.StartAnimation("Opacity", m.Travel is not null || m.Path is not null ? Once(a, m.Seconds) : Times(a));
        }
        if (m.Props.Length > 0)
        {
            _props = new MoveProps(_v);
            _props.Start(m, BodyOffset + BodySize / 2, bw, flip);
        }
        if (m.Circle > 0)
        {
            var start = TopLeft;
            float r = m.Circle * bw, t = 0, total = m.Seconds;
            _step = dt =>
            {
                t = MathF.Min(total, t + dt);
                float a = 2 * MathF.PI * (t / m.Cycle);
                TopLeft = Clamp(start + new Vector2(r * MathF.Sin(a), r * (1 - MathF.Cos(a))));   // the sheet's path: from the top, clockwise
                if (t < total) return true;
                _step = null;
                EndHeartMove(m);
                return _step != null;
            };
            return;
        }
        // #71 زعل: she stays low and dim a moment before she rises again (the sheet loops; she does it once).
        if (m.Kind == MotionKind.Sink)
        {
            Wait(m.Seconds + 1.2f, () => RiseAndEnd(m));
            return;
        }
        if (StartSheetTravel(m, target)) return;
        Wait(m.Seconds, () => EndHeartMove(m));
    }

    private static KeyFrameAnimation Once(KeyFrameAnimation a, float seconds)
    {
        a.Duration = TimeSpan.FromSeconds(seconds);
        a.IterationBehavior = AnimationIterationBehavior.Count;
        a.IterationCount = 1;
        return a;
    }

    /// <summary>−1 when the pointer is on her left (the sheet's way), +1 on her right.</summary>
    private float PointerSide()
    {
        var p = Native.CursorPos();
        return p.X < Centre.X ? -1f : 1f;
    }

    /// <summary>0.25: her window follows the sheet — its keys (#61, #87, #89, #92), its path (#82, #85, #96, #98) or the
    /// way to a target (#51–53) — once over the move. False: the move does not travel.</summary>
    private bool StartSheetTravel(HeartMove m, Vector2? target)
    {
        if (m.Travel is null && m.Path is null && m.Toward is null) return false;
        float bw = BodySize.X, secs = m.Seconds, t = 0;
        var start = TopLeft;
        Func<float, Vector2> offset;
        if (m.Toward is { } toward)
        {
            var goal = target ?? DefaultTarget(m.Kind);
            offset = u => (goal - start) * SheetKeys.At(toward, u);
        }
        else
        {
            var path = m.Path is { } d ? new SheetPath(d) : null;
            // A path (paced, as the sheet) starts and stops from rest like a flight; keyed travel keeps the sheet's keyTimes.
            Func<float, Vector2> sheet = path is not null ? u => path.Offset(Sahar.Core.Life.FlightPath.Ease(u)) / m.PathUnits * bw : u => SheetKeys.At(m.Travel!, u) * bw;
            var cursor = Native.CursorPos();
            RectF[] avoid = [new RectF(cursor.X - 80, cursor.Y - 80, 160, 160), .. ExtraAvoid?.Invoke() ?? []];
            var work = Monitor.WorkF;
            var dir = MovePlan.Plan(sheet, Body, work, avoid) ?? new Vector2(Centre.X > work.X + work.Width / 2 ? -1 : 1, 1);
            offset = u => sheet(u) * dir;
        }
        _step = dt =>
        {
            t = MathF.Min(1, t + dt / secs);
            TopLeft = Clamp(start + offset(t));
            _props?.Lead(lead => offset(MathF.Min(1, t + lead / secs)) - offset(t));
            if (t < 1) return true;
            _step = null;
            if (m.Opacity is { } op && op[^1].V < 1) Wait(1.2f, () => RiseAndEnd(m, rise: false));   // #89: she rests dim, then brightens
            else EndHeartMove(m);
            return _step != null;
        };
        UpdateTicker();
        return true;
    }

    /// <summary>The show and the link (no trigger): where a window move goes by itself — #51 toward the screen's middle,
    /// #52 up to the top, #53 down to the bar.</summary>
    private Vector2 DefaultTarget(MotionKind k)
    {
        var work = Monitor.WorkF;
        return k switch
        {
            MotionKind.WindowTop => new Vector2(TopLeft.X, work.Y),
            MotionKind.WindowFollow => new Vector2(TopLeft.X, work.Bottom - BodySize.Y),
            _ => Clamp(Vector2.Lerp(TopLeft, new Vector2(work.X + work.Width / 2, work.Y + work.Height / 2) - BodySize / 2, 0.5f)),
        };
    }

    /// <summary>#63 بتطل من زر ابدأ: from behind a bottom bar at its start end, out and back as the sheet, then up out of
    /// the bar to rest. False on a side or top bar (she plays it where she is).</summary>
    private bool StartPeekStart(HeartMove m)
    {
        var (bar, edge, _) = Taskbar.Get(Monitor.Handle);
        if (edge != Edge.Bottom || bar.Width <= 0) return false;
        float dip = Monitor.DpiScale, bw = BodySize.X;
        var hidden = new Vector2(bar.X + 12 * dip, bar.Y);
        HoldStill();
        var clip = _v.Root.Compositor.CreateInsetClip();
        _v.Root.Clip = clip;
        void Clip() => clip.BottomInset = MathF.Max(0, _v.Position.Y + _v.CanvasPx.Height - bar.Y);   // nothing of her below the bar's edge
        TopLeft = hidden;
        Clip();
        _heartMove = true;
        _face(m.Eyes!.Value, m.Mouth!.Value, m.Seconds);
        float t = 0;
        _step = dt =>
        {
            t = MathF.Min(1, t + dt / m.Seconds);
            TopLeft = hidden + SheetKeys.At(m.Travel!, t) * bw;
            Clip();
            if (t < 1) return true;
            // Back behind the bar: up out of it to rest above it.
            _step = Travel(new Vector2(hidden.X, bar.Y - BodySize.Y - 4 * dip), 0.7f, EaseOut, _ => Clip(), done: () =>
            {
                _v.Root.Clip = null;
                EndHeartMove(m);
            });
            return true;
        };
        UpdateTicker();
        return true;
    }

    /// <summary>She rises back (eased, no jump) and brightens, then ends (#71 زعل, #89 بطارية خلصانة).</summary>
    private void RiseAndEnd(HeartMove m, bool rise = true)
    {
        var c = _v.Root.Compositor;
        if (rise)
        {
            var up = c.CreateVector3KeyFrameAnimation();
            up.InsertKeyFrame(1f, Vector3.Zero, c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.3f, 1f)));
            up.Duration = TimeSpan.FromSeconds(0.8);
            _v.Character.StartAnimation("Offset", up);
        }
        var bright = c.CreateScalarKeyFrameAnimation();
        bright.InsertKeyFrame(1f, 1f);
        bright.Duration = TimeSpan.FromSeconds(0.8);
        _v.Character.StartAnimation("Opacity", bright);
        Wait(0.85f, () => EndHeartMove(m));
    }

    private void EndHeartMove(HeartMove m)
    {
        ResetHeart();
        if (m.Expression is not null) _express("", true);   // back to her own face
        Squish();                                            // the spring settle
        Play(MotionKind.Hover);
    }

    /// <summary>Heart-move leftovers when any motion starts (or one ends): her character upright, in place, opaque; no props.</summary>
    private void ResetHeart()
    {
        if (!_heartMove) return;
        _heartMove = false;
        _props?.Dispose();
        _props = null;
        var ch = _v.Character;
        ch.StopAnimation("Offset");
        ch.StopAnimation("Opacity");
        ch.StopAnimation("RotationAngleInDegrees");
        ch.Offset = Vector3.Zero;
        ch.Opacity = 1;
        ch.RotationAngleInDegrees = 0;
        if (BodyScaleBusy)
        {
            BodyScaleBusy = false;
            ch.StopAnimation("Scale");
            ch.Scale = Vector3.One;
            _player.Reapply();
        }
    }
}
