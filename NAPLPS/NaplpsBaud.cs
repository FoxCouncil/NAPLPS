// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS;

/// <summary>
/// The line speeds a NAPLPS picture could arrive at, and the one canonical list of them.
///
/// NAPLPS drew as its bytes came down the wire, so line speed IS drawing speed - it is a property
/// of the presentation, not a rendering preference. Everything that paces a draw reads from here:
/// the editor's Speed menu, its live canvas, the export dialog, the CLI, and the visual corpus.
/// They used to disagree, which is how the same file could take three seconds in one place and
/// two minutes in another.
/// </summary>
public static class NaplpsBaud
{
    /// <summary>
    /// 1200 bps: the common videotex rate, and what most Prodigy subscribers actually saw.
    /// </summary>
    public const int Default = 1200;

    /// <summary>Draw with no pacing at all - as fast as the renderer can go.</summary>
    public const int Fastest = 0;

    /// <summary>Bits per byte on the wire, being 8N1 framing: 8 data, 1 start, 1 stop.</summary>
    public const double BitsPerByte = 10.0;

    /// <summary>Selectable rates, fastest first.</summary>
    public static readonly int[] Rates =
    [
        Fastest, 460800, 230400, 115200, 57600, 38400, 33600, 28800,
        19200, 14400, 9600, 2400, 1200, 300, 110,
    ];

    /// <summary>Human label for a rate, e.g. "1.2Kbps" or "Fastest".</summary>
    public static string Describe(int rate) => rate switch
    {
        <= 0 => "Fastest",
        >= 1000000 => $"{rate / 1000000.0:0.#}Mbps",
        >= 1000 => $"{rate / 1000.0:0.#}Kbps",
        _ => $"{rate}bps",
    };

    /// <summary>
    /// How long <paramref name="bytes"/> take to arrive at <paramref name="rate"/>, in milliseconds.
    /// Returns 0 when pacing is off.
    /// </summary>
    public static double MillisecondsFor(int bytes, int rate)
    {
        return rate > 0 ? bytes * BitsPerByte * 1000.0 / rate : 0;
    }

    /// <summary>
    /// One unit of a WAIT interval, in milliseconds. X3.110 5.3.2.8.2: the operand "gives the
    /// time delay in units of 1/10 of a second".
    /// </summary>
    public const int WaitUnitMilliseconds = 100;

    /// <summary>
    /// How long a WAIT command holds the picture when its coded interval is zero, in milliseconds.
    /// X3.110 5.3.2.8.2: "An operand of zero indicates a wait interval between zero and 1/10 of a
    /// second (inclusive) that is implementation-dependent." This decoder holds for the whole
    /// 1/10 of a second, so that the picture at the WAIT is seen.
    /// </summary>
    public const int WaitHoldMilliseconds = 100;

    /// <summary>
    /// How long a WAIT with a coded interval of <paramref name="tenths"/> units holds the picture,
    /// in milliseconds. An interval of zero holds for <see cref="WaitHoldMilliseconds"/>.
    /// </summary>
    public static int WaitMilliseconds(int tenths)
    {
        return tenths > 0 ? tenths * WaitUnitMilliseconds : WaitHoldMilliseconds;
    }

    /// <summary>
    /// How long a WAIT command holds the picture, in milliseconds. The interval is the first
    /// period of the command and every additional one (X3.110 5.3.2.8.2: additional data bytes
    /// "are treated as additional periods of waiting time"). A WAIT that is not valid is a null
    /// operation and holds for 0.
    /// </summary>
    public static int WaitMilliseconds(WaitCommand wait)
    {
        if (!wait.IsValid)
        {
            return 0;
        }

        int tenths = wait.WaitTime;

        foreach (byte period in wait.WaitTimes)
        {
            tenths += period;
        }

        return WaitMilliseconds(tenths);
    }

    /// <summary>
    /// The time on the line clock, in milliseconds, after <paramref name="bytes"/> coded bytes at
    /// <paramref name="rate"/> and <paramref name="waitMilliseconds"/> of WAIT holds. The holds do
    /// not change with the rate. Returns 0 when pacing is off.
    /// </summary>
    public static double ClockMilliseconds(long bytes, double waitMilliseconds, int rate)
    {
        return rate > 0 ? bytes * BitsPerByte * 1000.0 / rate + waitMilliseconds : 0;
    }
}
