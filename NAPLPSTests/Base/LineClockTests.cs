// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Buffers.Binary;
using System.Diagnostics;
using NAPLPS.Drawing;

namespace NAPLPSTests.Base;

/// <summary>
/// The live canvas and the APNG writer pace a draw from one line clock. These tests pin the clock,
/// and they pin that each player takes the time the clock gives: all coded bytes at the line rate,
/// and the coded interval of each WAIT (X3.110 5.3.2.8.2: units of 1/10 of a second, and each
/// additional data byte is an additional period).
/// </summary>
[TestClass]
public class LineClockTests
{
    private const int Baud = 1200;

    /// <summary>120 characters. Each is one command of one byte that draws.</summary>
    private static byte[] Text()
    {
        var data = new byte[120];

        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(0x41 + i % 26);
        }

        return data;
    }

    /// <summary>
    /// Two characters, SO, a WAIT, SI, two characters. The WAIT has one data byte for each period,
    /// in tenths of a second: with one period the stream is nine bytes.
    /// </summary>
    private static byte[] TextWithWait(params int[] tenths)
    {
        return [0x41, 0x42, 0x0E, 0x3D, 0x5C, .. tenths.Select(t => (byte)(0x40 | t)), 0x0F, 0x43, 0x44];
    }

    /// <summary>A WAIT command as the decoder makes it from its operand bytes.</summary>
    private static WaitCommand Wait(params byte[] operands)
    {
        return new WaitCommand(new(), 0x3D, new NaplpsOperands(operands));
    }

    /// <summary>One character, then 239 bytes that draw nothing.</summary>
    private static byte[] TextThenQuietBytes()
    {
        var data = new byte[240];
        Array.Fill(data, (byte)0x0F);
        data[0] = 0x41;

        return data;
    }

    /// <summary>The frame delays of an APNG, in milliseconds, read from its fcTL chunks.</summary>
    private static List<double> FrameDelays(byte[] apng)
    {
        var delays = new List<double>();
        int offset = 8;

        while (offset + 8 <= apng.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(apng.AsSpan(offset));
            string kind = System.Text.Encoding.ASCII.GetString(apng, offset + 4, 4);

            if (kind == "fcTL")
            {
                int numerator = BinaryPrimitives.ReadUInt16BigEndian(apng.AsSpan(offset + 8 + 20));
                int denominator = BinaryPrimitives.ReadUInt16BigEndian(apng.AsSpan(offset + 8 + 22));
                delays.Add(numerator * 1000.0 / (denominator == 0 ? 100 : denominator));
            }

            offset += 12 + length;
        }

        return delays;
    }

    private static List<double> ApngDelays(byte[] stream, int baud, int delayHundredths = 5)
    {
        var naplps = NaplpsFormat.FromBytes(stream);

        using var context = new DrawContext(naplps, new SixLabors.ImageSharp.Size(640, 480)) { BaudRate = baud };
        using var output = new MemoryStream();
        context.RenderApngToStream(output, delayHundredths);

        return FrameDelays(output.ToArray());
    }

    /// <summary>One step of the frame grid of a baud-paced APNG, in milliseconds.</summary>
    private const double GridStep = 20.0;

    private static async Task<double> LiveMilliseconds(byte[] stream, int baud)
    {
        var naplps = NaplpsFormat.FromBytes(stream);

        using var context = new DrawContext(naplps, new SixLabors.ImageSharp.Size(640, 480)) { BaudRate = baud };
        var timer = Stopwatch.StartNew();
        await context.RenderAsync(CancellationToken.None, 0);

        return timer.Elapsed.TotalMilliseconds;
    }

    [TestMethod]
    public void ClockCountsBytesAndWaitHolds()
    {
        Assert.AreEqual(1000.0, NaplpsBaud.ClockMilliseconds(120, 0, 1200), 1e-9);
        Assert.AreEqual(1300.0, NaplpsBaud.ClockMilliseconds(120, 300, 1200), 1e-9);
        Assert.AreEqual(125.0, NaplpsBaud.ClockMilliseconds(120, 0, 9600), 1e-9);
        Assert.AreEqual(0.0, NaplpsBaud.ClockMilliseconds(120, 300, NaplpsBaud.Fastest), 1e-9);

        // The bytes take less time at a higher rate. A hold is a time and stays as it is.
        Assert.AreEqual(1000.0 + 2500.0, NaplpsBaud.ClockMilliseconds(120, 2500, 1200), 1e-9);
        Assert.AreEqual(125.0 + 2500.0, NaplpsBaud.ClockMilliseconds(120, 2500, 9600), 1e-9);
    }

    [TestMethod]
    public void AWaitHoldsForItsCodedIntervalInTenthsOfASecond()
    {
        Assert.AreEqual(100, NaplpsBaud.WaitMilliseconds(1));
        Assert.AreEqual(1000, NaplpsBaud.WaitMilliseconds(10));
        Assert.AreEqual(6300, NaplpsBaud.WaitMilliseconds(63));

        // One period: bits 6 to 1 of the data byte.
        Assert.AreEqual(1000, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x4A)));
        Assert.AreEqual(100, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x41)));
        Assert.AreEqual(6300, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x7F)));

        // Each additional data byte is an additional period: 6.3 s + 3.0 s, and 1.0 + 2.0 + 3.0 + 0.3 s.
        Assert.AreEqual(9300, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x7F, 0x5E)));
        Assert.AreEqual(6300, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x4A, 0x54, 0x5E, 0x43)));

        // The 8-bit form of the same command.
        Assert.AreEqual(2500, NaplpsBaud.WaitMilliseconds(Wait(0xDC, 0xD9)));
    }

    [TestMethod]
    public void AWaitOfZeroHoldsForTheFixedTimeAndANullWaitDoesNotHold()
    {
        // X3.110 5.3.2.8.2: an operand of zero is a wait between zero and 1/10 of a second.
        Assert.IsTrue(NaplpsBaud.WaitHoldMilliseconds is >= 0 and <= 100, $"{NaplpsBaud.WaitHoldMilliseconds} ms for an interval of zero");
        Assert.AreEqual(100, NaplpsBaud.WaitHoldMilliseconds);

        Assert.AreEqual(NaplpsBaud.WaitHoldMilliseconds, NaplpsBaud.WaitMilliseconds(0));
        Assert.AreEqual(NaplpsBaud.WaitHoldMilliseconds, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x40)));
        Assert.AreEqual(NaplpsBaud.WaitHoldMilliseconds, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x40, 0x40)));

        // The fixed time is for a whole interval of zero only: a zero period beside 0.5 s adds nothing.
        Assert.AreEqual(500, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x40, 0x45)));

        // A WAIT with another fixed format byte, or without an interval, is a null operation.
        Assert.AreEqual(0, NaplpsBaud.WaitMilliseconds(Wait(0x50, 0x42)));
        Assert.AreEqual(0, NaplpsBaud.WaitMilliseconds(Wait(0x5C)));
    }

    [TestMethod]
    public void ClockStartsAtTheFirstPicture()
    {
        var clock = new NaplpsLineClock(1200);

        // Commands that draw nothing before the first picture do not move the clock.
        Assert.AreEqual(-1.0, clock.Pass(12, draws: false));
        Assert.IsFalse(clock.Started);
        Assert.AreEqual(0.0, clock.Milliseconds, 1e-9);

        // The first drawn command shows at zero. Its bytes then go on the clock.
        Assert.AreEqual(0.0, clock.Pass(12, draws: true), 1e-9);
        Assert.IsTrue(clock.Started);
        Assert.AreEqual(100.0, clock.Milliseconds, 1e-9);

        // From then on a command that draws nothing moves the clock as well.
        Assert.AreEqual(100.0, clock.Pass(12, draws: false), 1e-9);
        Assert.AreEqual(200.0, clock.Milliseconds, 1e-9);
    }

    [TestMethod]
    public void WaitShowsAfterItsBytesAndThenHolds()
    {
        var clock = new NaplpsLineClock(1200);
        clock.Pass(12, draws: true);

        Assert.AreEqual(125.0, clock.Pass(3, draws: false, waitMilliseconds: 1000), 1e-9);
        Assert.AreEqual(125.0 + 1000.0, clock.Milliseconds, 1e-9);

        // A WAIT that starts the clock counts only its hold.
        var second = new NaplpsLineClock(1200);

        Assert.AreEqual(0.0, second.Pass(3, draws: false, waitMilliseconds: 500), 1e-9);
        Assert.AreEqual(500.0, second.Milliseconds, 1e-9);
    }

    [TestMethod]
    public void ClockAddsTheIntervalOfEachWait()
    {
        foreach (int baud in new[] { 1200, 9600 })
        {
            double perByte = 10.0 * 1000.0 / baud;
            var clock = new NaplpsLineClock(baud);

            clock.Pass(12, draws: true);

            // A WAIT of 0.5 s shows after its three bytes; the clock then stands 500 ms later.
            Assert.AreEqual(15 * perByte, clock.Pass(3, draws: false, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x45))), 1e-9, $"{baud} baud");
            Assert.AreEqual(15 * perByte + 500.0, clock.Milliseconds, 1e-9, $"{baud} baud");

            // Bytes that draw nothing go on the clock after the hold.
            Assert.AreEqual(15 * perByte + 500.0, clock.Pass(12, draws: false), 1e-9, $"{baud} baud");

            // A WAIT of two periods, 6.3 s and 3.0 s, in four bytes.
            Assert.AreEqual(31 * perByte + 500.0, clock.Pass(4, draws: false, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x7F, 0x5E))), 1e-9, $"{baud} baud");
            Assert.AreEqual(31 * perByte + 500.0 + 9300.0, clock.Milliseconds, 1e-9, $"{baud} baud");

            // A WAIT of zero holds for the fixed time.
            clock.Pass(3, draws: false, NaplpsBaud.WaitMilliseconds(Wait(0x5C, 0x40)));
            Assert.AreEqual(34 * perByte + 500.0 + 9300.0 + NaplpsBaud.WaitHoldMilliseconds, clock.Milliseconds, 1e-9, $"{baud} baud");

            // A WAIT that is a null operation is a command that draws nothing: its bytes only.
            clock.Pass(3, draws: false, NaplpsBaud.WaitMilliseconds(Wait(0x50, 0x42)));
            Assert.AreEqual(37 * perByte + 500.0 + 9300.0 + NaplpsBaud.WaitHoldMilliseconds, clock.Milliseconds, 1e-9, $"{baud} baud");
        }
    }

    [TestMethod]
    public void ApngTakesTheTimeOfTheLineClock()
    {
        // (stream, bytes on the clock, milliseconds of WAIT holds)
        var cases = new (byte[] Stream, int Bytes, int WaitMilliseconds)[]
        {
            (Text(), 120, 0),
            (TextWithWait(10), 9, 1000),
            (TextThenQuietBytes(), 240, 0),
        };

        foreach (var (stream, bytes, waitMilliseconds) in cases)
        {
            double clock = NaplpsBaud.ClockMilliseconds(bytes, waitMilliseconds, Baud);
            var delays = ApngDelays(stream, Baud);
            double sum = delays.Sum();

            // The frames end on the first grid tick at or after the end of the clock, and the
            // last picture holds for one tick at least: two grid steps over the clock at most.
            Assert.IsTrue(sum >= clock - 1e-6 && sum < clock + 2 * GridStep, $"{bytes} bytes, {waitMilliseconds} ms of WAIT: the frames take {sum} ms, the clock gives {clock} ms");
        }
    }

    [TestMethod]
    public void PacedApngHoldsTheWaitPictureForTheIntervalOfTheWait()
    {
        // (periods in tenths of a second, bytes of the stream, hold in milliseconds)
        var cases = new (int[] Tenths, int Bytes, int Hold)[]
        {
            ([1], 9, 100),
            ([10], 9, 1000),
            ([25], 9, 2500),
            ([63, 30], 10, 9300),
            ([0], 9, NaplpsBaud.WaitHoldMilliseconds),
        };

        foreach (int baud in new[] { 1200, 9600 })
        {
            foreach (var (tenths, bytes, hold) in cases)
            {
                string name = $"WAIT {string.Join("+", tenths)} at {baud} baud";
                double clock = NaplpsBaud.ClockMilliseconds(bytes, hold, baud);
                var delays = ApngDelays(TextWithWait(tenths), baud);

                Assert.IsTrue(delays.Sum() >= clock - 1e-6 && delays.Sum() < clock + 2 * GridStep, $"{name}: the frames take {delays.Sum()} ms, the clock gives {clock} ms");

                // The picture that shows at the WAIT stays for the hold and for the one byte (SI)
                // between the WAIT and the next character, on the frame grid.
                double held = hold + NaplpsBaud.MillisecondsFor(1, baud);

                Assert.IsTrue(Math.Abs(delays.Max() - held) <= GridStep, $"{name}: the longest frame is {delays.Max()} ms, the hold is {held} ms");
            }
        }
    }

    [TestMethod]
    public void UnpacedApngHoldsTheWaitPictureForTheIntervalOfTheWait()
    {
        // With pacing off a command takes one base delay. The stream gives five pictures: A,
        // AB (with SO), the picture at the WAIT (with SI), ABC and ABCD.
        var cases = new (int[] Tenths, int Hold)[]
        {
            ([1], 100),
            ([10], 1000),
            ([25], 2500),
            ([63, 30], 9300),
            ([0], NaplpsBaud.WaitHoldMilliseconds),
        };

        foreach (int delayHundredths in new[] { 5, 2, 20 })
        {
            double step = delayHundredths * 10.0;

            foreach (var (tenths, hold) in cases)
            {
                var delays = ApngDelays(TextWithWait(tenths), NaplpsBaud.Fastest, delayHundredths);

                CollectionAssert.AreEqual(new[] { step, 2 * step, hold + step, step, step }, delays, $"WAIT {string.Join("+", tenths)} with a base delay of {step} ms: {string.Join(", ", delays)}");
            }
        }
    }

    [TestMethod]
    public void ApngFileAndApngImageCarryTheIntervalOfTheWait()
    {
        // WAIT of 2.5 s at 1200 baud, written to a file.
        var naplps = NaplpsFormat.FromBytes(TextWithWait(25));
        string path = Path.Combine(Path.GetTempPath(), $"naplps-wait-{Guid.NewGuid():N}.png");

        try
        {
            using (var context = new DrawContext(naplps, new SixLabors.ImageSharp.Size(640, 480)) { BaudRate = Baud })
            {
                context.RenderApngToFile(path);
            }

            var delays = FrameDelays(System.IO.File.ReadAllBytes(path));
            double clock = NaplpsBaud.ClockMilliseconds(9, 2500, Baud);

            Assert.IsTrue(delays.Sum() >= clock - 1e-6 && delays.Sum() < clock + 2 * GridStep, $"the file takes {delays.Sum()} ms, the clock gives {clock} ms");
            Assert.IsTrue(Math.Abs(delays.Max() - (2500 + NaplpsBaud.MillisecondsFor(1, Baud))) <= GridStep, $"the longest frame of the file is {delays.Max()} ms");
        }
        finally
        {
            System.IO.File.Delete(path);
        }

        // The APNG that is built in memory takes its frames from the same sequence.
        using var second = new DrawContext(NaplpsFormat.FromBytes(TextWithWait(25)), new SixLabors.ImageSharp.Size(640, 480)) { BaudRate = NaplpsBaud.Fastest };
        using var image = second.RenderToApng();

        var held = Enumerable.Range(0, image.Frames.Count).Select(i =>
        {
            var delay = image.Frames[i].Metadata.GetFormatMetadata(SixLabors.ImageSharp.Formats.Png.PngFormat.Instance).FrameDelay;

            return delay.Numerator * 1000.0 / delay.Denominator;
        }).ToList();

        Assert.AreEqual(2500.0 + 50.0, held.Max(), 1e-9, $"frames of the image: {string.Join(", ", held)}");
    }

    [TestMethod]
    public void ApngHasNoFrameThatABrowserPlaysSlowly()
    {
        // At 1200 baud a character takes 8.3 ms. Browsers hold a frame of 10 ms or less for 100 ms.
        var delays = ApngDelays(Text(), Baud);

        Assert.IsTrue(delays.Count > 1, "the text gives more than one frame");

        foreach (double delay in delays)
        {
            Assert.IsTrue(delay >= 20.0, $"frame of {delay} ms");
        }
    }

    [TestMethod]
    public void ApngAtAHighRateKeepsTheTimeOfTheLineClock()
    {
        // 120 bytes at 9600 baud are 125 ms: under one grid step for each command.
        var delays = ApngDelays(Text(), 9600);
        double sum = delays.Sum();

        Assert.IsTrue(sum >= 125.0 - 1e-6 && sum < 125.0 + 20.0, $"the frames take {sum} ms");

        foreach (double delay in delays)
        {
            Assert.IsTrue(delay >= 20.0, $"frame of {delay} ms");
        }
    }

    [TestMethod]
    public async Task LivePlayerTakesTheTimeOfTheLineClock()
    {
        // 120 bytes at 2400 baud are 500 ms. The player does not finish before the clock; the
        // upper limit is wide because the test machine can be busy.
        double clock = NaplpsBaud.ClockMilliseconds(120, 0, 2400);
        double took = await LiveMilliseconds(Text(), 2400);

        Assert.IsTrue(took >= clock - 2.0 && took < clock + 400.0, $"the live player took {took} ms, the clock gives {clock} ms");
    }

    [TestMethod]
    public async Task LivePlayerGivesTimeToBytesThatDrawNothing()
    {
        // One character and 239 bytes that draw nothing: 240 bytes at 4800 baud are 500 ms.
        double clock = NaplpsBaud.ClockMilliseconds(240, 0, 4800);
        double took = await LiveMilliseconds(TextThenQuietBytes(), 4800);

        Assert.IsTrue(took >= clock - 2.0 && took < clock + 400.0, $"the live player took {took} ms, the clock gives {clock} ms");
    }

    [TestMethod]
    public async Task LivePlayerHoldsForTheIntervalOfEachWait()
    {
        // Nine bytes at 9600 baud are 9.4 ms, and the WAIT holds for 0.3 s.
        double clock = NaplpsBaud.ClockMilliseconds(9, 300, 9600);
        double took = await LiveMilliseconds(TextWithWait(3), 9600);

        Assert.IsTrue(took >= clock - 2.0 && took < clock + 400.0, $"the live player took {took} ms, the clock gives {clock} ms");

        // Two periods, 0.2 s and 0.3 s, in ten bytes.
        clock = NaplpsBaud.ClockMilliseconds(10, 500, 9600);
        took = await LiveMilliseconds(TextWithWait(2, 3), 9600);

        Assert.IsTrue(took >= clock - 2.0 && took < clock + 400.0, $"the live player took {took} ms, the clock gives {clock} ms");
    }

    [TestMethod]
    public async Task LivePlayerWithPacingOffHoldsForTheIntervalOfEachWait()
    {
        // With pacing off the bytes take no time. The WAIT of 0.4 s still holds.
        double took = await LiveMilliseconds(TextWithWait(4), NaplpsBaud.Fastest);

        Assert.IsTrue(took >= 400.0 - 2.0 && took < 400.0 + 400.0, $"the live player took {took} ms for a WAIT of 400 ms");

        // The same text without the WAIT does not hold.
        double plain = await LiveMilliseconds([0x41, 0x42, 0x0E, 0x0F, 0x43, 0x44], NaplpsBaud.Fastest);

        Assert.IsTrue(plain < 200.0, $"the live player took {plain} ms without a WAIT");
    }
}
