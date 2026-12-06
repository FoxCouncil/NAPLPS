// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Scribble tool — press, drag a continuous path, release. Captures pointer samples (mouse,
/// touch or pen alike) and emits an IncrementalLine command that traces them as a chain of
/// fixed-size steps: motion code 01 = X step, 10 = Y step, 11 = X and Y step, with meta
/// opcodes 00 01 / 00 10 / 00 11 reversing the X / Y / both step signs when the path turns.
/// </summary>
public class IncrementalLineTool : EditorToolBase
{
    public override string Name => "IncrementalLine";

    public override bool EmitsLineGeometry => true;

    private readonly List<(float X, float Y)> _samples = [];

    /// <summary>Preferred motion step in unit-screen coordinates: 1/256, the finest step the
    /// default 3-byte multi-value operand (9 bits per axis) can carry. Wider operands could
    /// carry a finer step, but the command grows in proportion.</summary>
    internal const float PreferredStep = 1f / 256f;

    /// <summary>Squared distance below which a new pointer sample is dropped.</summary>
    internal const float MinSampleDistanceSquared = PreferredStep * PreferredStep;

    /// <summary>The motion step for a file whose coordinates are <paramref name="multiByteValue"/>
    /// bytes wide: the preferred step, or the operand's own resolution where that is coarser
    /// (1/32 at 2 bytes). Always a value the operand carries exactly.</summary>
    internal static float StepFor(int multiByteValue)
    {
        float resolution = 1f / (1 << (Math.Clamp(multiByteValue, 1, 8) * 3 - 1));
        return MathF.Max(PreferredStep, resolution);
    }

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        _samples.Clear();
        _samples.Add((normX, normY));
        StartX = normX;
        StartY = normY;
        CurrentX = normX;
        CurrentY = normY;
        IsDragging = true;
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        if (!IsDragging) { return; }

        // Skip samples closer than one motion step: they cannot change the encoded path.
        var last = _samples[^1];
        float dx = normX - last.X;
        float dy = normY - last.Y;
        if (dx * dx + dy * dy < MinSampleDistanceSquared) { return; }

        _samples.Add((normX, normY));
        CurrentX = normX;
        CurrentY = normY;
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        IsDragging = false;
        if (_samples.Count < 2) { return []; }

        // The stroke starts where the pen will really be once POINT SET is coded.
        _samples[0] = (Snap(_samples[0].X), Snap(_samples[0].Y));

        var codes = BuildMotionCodesFromSamples(_samples, MultiByteValue, out float stepDx, out float stepDy);

        // Shorter than one step: nothing to draw.
        if (codes.Length == 0)
        {
            return [];
        }

        return
        [
            NaplpsCommandBuilder.BuildPointSetAbsolute(_samples[0].X, _samples[0].Y, MultiByteValue),
            NaplpsCommandBuilder.BuildIncrementalLine(stepDx, stepDy, codes, MultiByteValue),
        ];
    }

    public override string? ToolHint => IsDragging
        ? $"Scribble: drag a free-form path → committed as a uniform-step polyline. {_samples.Count} sample(s)."
        : "Scribble: press and drag to trace a polyline (IncrementalLine motion codes).";

    public override ToolPreview? GetPreview()
    {
        if (!IsDragging || _samples.Count < 2) { return null; }

        // Preview the QUANTIZED staircase the commit will actually emit — NOT the raw samples.
        // The mismatch between a smooth drag and the uniform-step result is exactly what made
        // the tool feel "ambiguous"; replaying the same motion codes makes preview == result.
        var codes = BuildMotionCodesFromSamples(_samples, MultiByteValue, out float stepDx, out float stepDy);
        var pts = IntegrateMotionCodes(_samples[0], stepDx, stepDy, codes);
        var preview = new ToolPreview { Shape = PreviewShape.Polygon };
        foreach (var p in pts) { preview.Points.Add(p); }
        return preview;
    }

    public override void Reset()
    {
        _samples.Clear();
        base.Reset();
    }

    public override void AbortGesture()
    {
        _samples.Clear();
        base.AbortGesture();
    }

    /// <summary>
    /// Convert a sample-point polyline into the (stepDx, stepDy, codes[]) triple that
    /// BuildIncrementalLine expects. Walks from sample to sample in fixed steps: each step
    /// moves X, Y or both by one step toward the next sample (an 8-direction chain code),
    /// reversing the X / Y step sign with a meta opcode whenever the path turns back on
    /// that axis. The step is one the operand carries exactly at the file's coordinate
    /// width, so the decoder replays exactly the step this walk assumed.
    /// </summary>
    internal static byte[] BuildMotionCodesFromSamples(List<(float X, float Y)> samples, int multiByteValue, out float stepDx, out float stepDy)
    {
        float sx = StepFor(multiByteValue);
        float sy = sx;
        stepDx = sx;
        stepDy = sy;

        var codes = new List<byte>();
        if (samples.Count < 2 || sx <= 0 || sy <= 0)
        {
            return codes.ToArray();
        }

        // Hand and digitizer jitter of about one step makes the walk reverse for a single
        // step, which renders as tick marks along the stroke. Walk a smoothed copy instead.
        var path = Smooth(samples);

        int signX = 1, signY = 1;
        float cx = path[0].X, cy = path[0].Y;

        for (int i = 1; i < path.Count; i++)
        {
            var (tx, ty) = path[i];

            while (true)
            {
                float ex = tx - cx;
                float ey = ty - cy;
                bool moveX = MathF.Abs(ex) >= sx / 2;
                bool moveY = MathF.Abs(ey) >= sy / 2;

                if (!moveX && !moveY)
                {
                    break;
                }

                bool flipX = moveX && (ex < 0 ? -1 : 1) != signX;
                bool flipY = moveY && (ey < 0 ? -1 : 1) != signY;

                if (flipX && flipY)
                {
                    codes.Add(0x00); codes.Add(0x03);  // meta: reverse both signs
                }
                else if (flipX)
                {
                    codes.Add(0x00); codes.Add(0x01);  // meta: reverse X sign
                }
                else if (flipY)
                {
                    codes.Add(0x00); codes.Add(0x02);  // meta: reverse Y sign
                }

                if (flipX) { signX = -signX; }
                if (flipY) { signY = -signY; }

                codes.Add(moveX && moveY ? (byte)0x03 : moveX ? (byte)0x01 : (byte)0x02);

                if (moveX) { cx += signX * sx; }
                if (moveY) { cy += signY * sy; }
            }
        }

        return codes.ToArray();
    }

    /// <summary>Half-width of the moving-average window applied before encoding.</summary>
    private const int SmoothRadius = 2;

    /// <summary>Turns sharper than this (cosine of 60 degrees) count as deliberate corners and
    /// are not smoothed.</summary>
    private const float CornerCosine = 0.5f;

    /// <summary>Centered moving average over the samples. The first and last samples are kept
    /// exactly so the stroke starts and ends where the user pressed and lifted, and so is
    /// any sample at a sharp turn, so deliberate corners stay sharp.</summary>
    internal static List<(float X, float Y)> Smooth(List<(float X, float Y)> samples)
    {
        if (samples.Count <= 2)
        {
            return samples;
        }

        var smoothed = new List<(float X, float Y)>(samples.Count) { samples[0] };

        for (int i = 1; i < samples.Count - 1; i++)
        {
            int radius = Math.Min(SmoothRadius, Math.Min(i, samples.Count - 1 - i));

            if (IsCorner(samples, i, radius))
            {
                smoothed.Add(samples[i]);
                continue;
            }

            float sx = 0, sy = 0;

            for (int k = i - radius; k <= i + radius; k++)
            {
                sx += samples[k].X;
                sy += samples[k].Y;
            }

            int n = radius * 2 + 1;
            smoothed.Add((sx / n, sy / n));
        }

        smoothed.Add(samples[^1]);
        return smoothed;
    }

    private static bool IsCorner(List<(float X, float Y)> samples, int i, int radius)
    {
        var (ax, ay) = (samples[i].X - samples[i - radius].X, samples[i].Y - samples[i - radius].Y);
        var (bx, by) = (samples[i + radius].X - samples[i].X, samples[i + radius].Y - samples[i].Y);
        float lengths = MathF.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by));

        return lengths > 0 && (ax * bx + ay * by) / lengths < CornerCosine;
    }

    /// <summary>Replay the (step, codes) chain produced by
    /// <see cref="BuildMotionCodesFromSamples"/> back into a polyline, so a preview can show the
    /// exact quantized path the command encodes. Same rules as IncrementalLineCommand's decoder:
    /// 01 = X step, 10 = Y step, 11 = X and Y step; meta 00 then 01 / 10 / 11 reverses the
    /// X / Y / both signs (00 00, the draw toggle, is never emitted by this tool).</summary>
    internal static List<(float X, float Y)> IntegrateMotionCodes((float X, float Y) start, float stepDx, float stepDy, byte[] codes)
    {
        var pts = new List<(float X, float Y)> { start };
        float x = start.X, y = start.Y;
        int signX = 1, signY = 1;

        for (int i = 0; i < codes.Length; i++)
        {
            if (codes[i] == 0x00)
            {
                i++;
                if (i >= codes.Length) { break; }
                if (codes[i] == 0x01) { signX = -signX; }
                else if (codes[i] == 0x02) { signY = -signY; }
                else if (codes[i] == 0x03) { signX = -signX; signY = -signY; }
                continue;
            }

            if (codes[i] is 0x01 or 0x03) { x += signX * stepDx; }
            if (codes[i] is 0x02 or 0x03) { y += signY * stepDy; }
            pts.Add((x, y));
        }

        return pts;
    }
}
