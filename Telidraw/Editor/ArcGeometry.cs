// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// The curve an ARC command draws, as a polyline: a circle when the end point coincides with
/// the start (the through point is then the far end of a diameter), otherwise the circular
/// arc from start to end through the intermediate point. Shared by the Arc tool's preview and
/// by hit-testing, so what can be clicked is what is drawn.
/// </summary>
public static class ArcGeometry
{
    private const int Segments = 48;

    public static List<(float X, float Y)> Sample((float X, float Y) start, (float X, float Y) through, (float X, float Y) end)
    {
        bool closed = MathF.Abs(end.X - start.X) < 1e-5f && MathF.Abs(end.Y - start.Y) < 1e-5f;

        return closed ? SampleCircle(start, through) : SampleArc(start, through, end);
    }

    /// <summary>The full circle whose diameter runs from <paramref name="start"/> to <paramref name="farEnd"/>.</summary>
    public static List<(float X, float Y)> SampleCircle((float X, float Y) start, (float X, float Y) farEnd)
    {
        float centreX = (start.X + farEnd.X) * 0.5f;
        float centreY = (start.Y + farEnd.Y) * 0.5f;
        float radius = MathF.Sqrt((farEnd.X - start.X) * (farEnd.X - start.X) + (farEnd.Y - start.Y) * (farEnd.Y - start.Y)) * 0.5f;
        float from = MathF.Atan2(start.Y - centreY, start.X - centreX);

        var points = new List<(float X, float Y)>(Segments + 1);

        for (int i = 0; i <= Segments; i++)
        {
            float angle = from + i / (float)Segments * 2f * MathF.PI;
            points.Add((centreX + radius * MathF.Cos(angle), centreY + radius * MathF.Sin(angle)));
        }

        return points;
    }

    /// <summary>Sample points along the circular arc that passes through a, b, c (in that
    /// order). Falls back to the straight polyline when the three points are near-collinear,
    /// which is also what the command draws.</summary>
    public static List<(float X, float Y)> SampleArc((float X, float Y) a, (float X, float Y) b, (float X, float Y) c)
    {
        // Circumcenter of triangle ABC. |D| proportional to twice the signed area — small
        // means near-collinear, so no well-defined circle.
        float D = 2f * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));

        if (MathF.Abs(D) < 1e-6f)
        {
            return [a, b, c];
        }

        float aSq = a.X * a.X + a.Y * a.Y;
        float bSq = b.X * b.X + b.Y * b.Y;
        float cSq = c.X * c.X + c.Y * c.Y;

        float cx = (aSq * (b.Y - c.Y) + bSq * (c.Y - a.Y) + cSq * (a.Y - b.Y)) / D;
        float cy = (aSq * (c.X - b.X) + bSq * (a.X - c.X) + cSq * (b.X - a.X)) / D;

        float radius = MathF.Sqrt((a.X - cx) * (a.X - cx) + (a.Y - cy) * (a.Y - cy));

        float angleA = MathF.Atan2(a.Y - cy, a.X - cx);
        float angleB = MathF.Atan2(b.Y - cy, b.X - cx);
        float angleC = MathF.Atan2(c.Y - cy, c.X - cx);

        // Direction choice: sweep from A to C the way that actually passes through B.
        float ccwFull = NormalizeAngle(angleC - angleA);
        float ccwMid = NormalizeAngle(angleB - angleA);
        bool sweepCCW = ccwMid < ccwFull;

        float sweep = sweepCCW ? ccwFull : ccwFull - 2f * MathF.PI;

        var points = new List<(float X, float Y)>(Segments + 1);

        for (int i = 0; i <= Segments; i++)
        {
            float angle = angleA + i / (float)Segments * sweep;
            points.Add((cx + radius * MathF.Cos(angle), cy + radius * MathF.Sin(angle)));
        }

        return points;
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle < 0f)
        {
            angle += 2f * MathF.PI;
        }

        while (angle >= 2f * MathF.PI)
        {
            angle -= 2f * MathF.PI;
        }

        return angle;
    }
}
