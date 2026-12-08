// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS;

/// <summary>
/// The line clock that one paced draw runs on. The live canvas and the APNG writer both move it
/// with <see cref="Pass"/>, so the two cannot disagree on when a command shows.
///
/// The clock starts at the first command that shows a picture: a drawn command or a WAIT. From
/// then on every coded byte and every WAIT hold moves the clock, whether or not the command draws.
/// A drawn command shows as its first byte arrives. A WAIT shows after its bytes and then holds
/// for its coded interval (<see cref="NaplpsBaud.WaitMilliseconds(WaitCommand)"/>).
/// </summary>
public struct NaplpsLineClock
{
    private readonly int rate;

    private long bytes;

    private double holdMilliseconds;

    public NaplpsLineClock(int rate)
    {
        this.rate = rate;
    }

    /// <summary>True from the first command that shows a picture.</summary>
    public bool Started { get; private set; }

    /// <summary>The time on the clock, in milliseconds.</summary>
    public readonly double Milliseconds => NaplpsBaud.ClockMilliseconds(bytes, holdMilliseconds, rate);

    /// <summary>
    /// Moves the clock over one command. Returns the time at which the picture of that command
    /// shows, in milliseconds, or -1 while the clock has not started.
    /// </summary>
    /// <param name="codedBytes">The length of the command on the line.</param>
    /// <param name="draws">True when the command drew.</param>
    /// <param name="waitMilliseconds">
    /// The hold of the command when it is a valid WAIT, in milliseconds
    /// (<see cref="NaplpsBaud.WaitMilliseconds(WaitCommand)"/>). 0 for every other command.
    /// </param>
    public double Pass(int codedBytes, bool draws, double waitMilliseconds = 0)
    {
        bool wait = waitMilliseconds > 0;

        if (!Started)
        {
            if (!draws && !wait)
            {
                return -1;
            }

            // The clock starts here, at zero. A WAIT that starts the clock counts only its hold.
            Started = true;

            if (wait)
            {
                holdMilliseconds += waitMilliseconds;
            }
            else
            {
                bytes += codedBytes;
            }

            return 0;
        }

        if (wait)
        {
            bytes += codedBytes;
            double shows = Milliseconds;
            holdMilliseconds += waitMilliseconds;

            return shows;
        }

        double before = Milliseconds;
        bytes += codedBytes;

        return before;
    }
}
