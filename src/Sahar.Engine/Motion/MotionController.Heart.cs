using System.Numerics;
using Sahar.Core.Motion;
using Windows.UI.Composition;

namespace Sahar.Engine.Motion;

/// <summary>
/// 0.22 her heart's moves (motions 38–47; the owner's sheets M3 #70–74, M4 #76–81, values in Core
/// <see cref="HeartMoves"/>): the sheet's keys played on her character (rotation about her middle, scale from her bottom,
/// offset in body widths, opacity) or a small circle on the motion clock, her face for it, then a little spring settle
/// (her squish) and back to hovering. Sheet #73 is Shy (17) and #75 Yawn (30), already hers.
/// </summary>
internal sealed partial class MotionController
{
    private bool _heartMove;

    private bool PlayHeart(MotionKind k)
    {
        if (HeartMoves.Of(k) is not { } m) return false;
        Reset(k);
        StartHeartMove(m);
        return true;
    }

    private void StartHeartMove(HeartMove m)
    {
        var c = _v.Root.Compositor;
        float bw = BodySize.X;
        var cycle = TimeSpan.FromSeconds(m.Cycle);
        _heartMove = true;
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
            foreach (var k in rot) a.InsertKeyFrame(k.T, k.V);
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
            foreach (var k in off) a.InsertKeyFrame(k.T, new Vector3(k.V.X * bw, k.V.Y * bw, 0));
            _v.Character.StartAnimation("Offset", Times(a));
        }
        if (m.Opacity is { } op)
        {
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var k in op) a.InsertKeyFrame(k.T, k.V);
            _v.Character.StartAnimation("Opacity", Times(a));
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
            Wait(m.Seconds + 1.2f, () =>
            {
                // She rises back, eased (no jump), and brightens.
                var up = c.CreateVector3KeyFrameAnimation();
                up.InsertKeyFrame(1f, Vector3.Zero, c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.3f, 1f)));
                up.Duration = TimeSpan.FromSeconds(0.8);
                _v.Character.StartAnimation("Offset", up);
                var bright = c.CreateScalarKeyFrameAnimation();
                bright.InsertKeyFrame(1f, 1f);
                bright.Duration = TimeSpan.FromSeconds(0.8);
                _v.Character.StartAnimation("Opacity", bright);
                Wait(0.85f, () => EndHeartMove(m));
            });
            return;
        }
        Wait(m.Seconds, () => EndHeartMove(m));
    }

    private void EndHeartMove(HeartMove m)
    {
        ResetHeart();
        if (m.Expression is not null) _express("", true);   // back to her own face
        Squish();                                            // the spring settle
        Play(MotionKind.Hover);
    }

    /// <summary>Heart-move leftovers when any motion starts (or one ends): her character upright, in place, opaque.</summary>
    private void ResetHeart()
    {
        if (!_heartMove) return;
        _heartMove = false;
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
